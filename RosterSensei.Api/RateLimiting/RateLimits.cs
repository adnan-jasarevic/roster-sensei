using System.Net;
using System.Net.Sockets;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using RosterSensei.Api.Middleware;

namespace RosterSensei.Api.RateLimiting;

// ASP.NET Core's rate limiter, configured from the RateLimiting section. Every limit is PermitLimit requests
// per WindowSeconds; a rejected request gets 429 with Retry-After.
// The counters live in memory, so they reset when the API restarts and with several API instances each one
// counts on its own.
public static class RateLimits
{
    // Per IP. Starting and finishing a Steam sign-in share one count, so one sign-in uses two.
    public const string SignIn = "signIn";
    // Per IP: signing in with a password, and changing it. The lockout after wrong passwords guards each
    // account on top of this.
    public const string Login = "login";
    public const string Register = "register";
    public const string Refresh = "refresh";
    // Per signed-in user (per IP when there is none).
    public const string Invites = "invites";
    public const string AccountData = "accountData";
    public const string Feedback = "feedback";
    public const string CalendarImport = "calendarImport";
    public const string CalendarSync = "calendarSync";
    // Per calendar link, not per IP: Google and Outlook fetch everyone's calendars from a few shared addresses.
    public const string CalendarSubscription = "calendarSubscription";

    private static readonly (string Policy, bool PerUser, int PermitLimit, int WindowSeconds)[] Defaults =
    [
        (SignIn, false, 20, 600),
        (Login, false, 10, 60),
        (Register, false, 5, 3600),
        (Refresh, false, 30, 60),
        (Invites, true, 30, 60),
        (AccountData, true, 10, 3600),
        (Feedback, true, 5, 3600),
        // A full 5,000-event calendar is 10 batches.
        (CalendarImport, true, 60, 3600),
        // Asked each time the calendar opens; cheap unless a link is due.
        (CalendarSync, true, 30, 60),
    ];

    public static IServiceCollection AddRosterSenseiRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("RateLimiting");
        // Off in the Testing environment (see ApiFactory); RateLimitTests switch it back on.
        var enabled = section.GetValue("Enabled", true);

        // A sliding window doesn't report when a permit comes back, so a rejection from one says Retry-After
        // the length of one segment: the earliest moment old requests can drop out of the window.
        var segments = new Dictionary<string, TimeSpan>();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                TimeSpan? retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) ? wait
                    : context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName is { } name
                        && segments.TryGetValue(name, out var segment) ? segment
                    : null;
                var reason = context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>() == null
                    && ChangeLimitKey(context.HttpContext) != null
                    ? "You're making changes too quickly."
                    : "Too many attempts.";
                var problem = ProblemResponses.TooManyRequests(context.HttpContext, retryAfter, reason);
                await context.HttpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
            };

            foreach (var (policy, perUser, permitLimit, windowSeconds) in Defaults)
            {
                var limit = section.GetSection(Capitalize(policy));
                var permits = limit.GetValue("PermitLimit", permitLimit);
                var window = TimeSpan.FromSeconds(limit.GetValue("WindowSeconds", windowSeconds));
                segments[policy] = window / SegmentsPerWindow;
                options.AddPolicy(policy, context => enabled
                    ? RateLimitPartition.GetSlidingWindowLimiter(perUser ? UserOrIp(context) : Ip(context), _ => Sliding(permits, window))
                    : RateLimitPartition.GetNoLimiter(string.Empty));
            }

            // Calendar apps fetch a link every few minutes at most; this is well above that and still stops a
            // script from hammering one. Requests without a token in the route share one count.
            {
                var limit = section.GetSection(Capitalize(CalendarSubscription));
                var permits = limit.GetValue("PermitLimit", 60);
                var window = TimeSpan.FromSeconds(limit.GetValue("WindowSeconds", 3600));
                segments[CalendarSubscription] = window / SegmentsPerWindow;
                options.AddPolicy(CalendarSubscription, context => enabled
                    ? RateLimitPartition.GetSlidingWindowLimiter(
                        "calendar:" + (context.Request.RouteValues["token"] as string ?? string.Empty),
                        _ => Sliding(permits, window))
                    : RateLimitPartition.GetNoLimiter(string.Empty));
            }

            // A generous ceiling per IP on everything else, so one client can't flood the API, and a limit per
            // signed-in user on changes, so one account can't fill the database with a script.
            if (enabled)
            {
                var global = section.GetSection("Global");
                var permits = global.GetValue("PermitLimit", 600);
                var window = TimeSpan.FromSeconds(global.GetValue("WindowSeconds", 60));
                var perIp = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    RateLimitPartition.GetFixedWindowLimiter(Ip(context), _ => Window(permits, window)));

                var changes = section.GetSection("Changes");
                var changePermits = changes.GetValue("PermitLimit", 60);
                var changeWindow = TimeSpan.FromSeconds(changes.GetValue("WindowSeconds", 60));
                var perUser = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    ChangeLimitKey(context) is { } key
                        ? RateLimitPartition.GetFixedWindowLimiter(key, _ => Window(changePermits, changeWindow))
                        : RateLimitPartition.GetNoLimiter(string.Empty));

                options.GlobalLimiter = PartitionedRateLimiter.CreateChained(perIp, perUser);
            }
        });
        return services;
    }

    // The endpoint limits use a sliding window, which doesn't allow a double burst around the edge of a
    // window like a fixed one does. The partitioned limiter disposes a key's limiter once all its permits are
    // back and it has sat idle for a few seconds, so the per-address state doesn't grow forever.
    private const int SegmentsPerWindow = 6;

    private static SlidingWindowRateLimiterOptions Sliding(int permits, TimeSpan window) => new()
    {
        PermitLimit = permits,
        Window = window,
        SegmentsPerWindow = SegmentsPerWindow,
        QueueLimit = 0,
        AutoReplenishment = true
    };

    private static FixedWindowRateLimiterOptions Window(int permits, TimeSpan window) => new()
    {
        PermitLimit = permits,
        Window = window,
        QueueLimit = 0,
        AutoReplenishment = true
    };

    // Behind a proxy this is only the client's address when ForwardedHeaders is set up (see Program.cs).
    // One IPv6 user usually gets a whole /64, so IPv6 addresses are grouped by that prefix; otherwise every
    // address in it would get its own allowance.
    internal static string Ip(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress;
        if (address == null)
            return "ip:" + IPAddress.None;

        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var bytes = address.GetAddressBytes();
            Array.Clear(bytes, 8, 8);
            address = new IPAddress(bytes);
        }

        return "ip:" + address;
    }

    // Changes (anything but reads) by a signed-in user count towards the change limit, except on endpoints
    // marked [SkipChangeLimit], which only overwrite a fixed amount of the user's own data.
    internal static string? ChangeLimitKey(HttpContext context)
    {
        var method = context.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
            return null;
        if (context.GetEndpoint()?.Metadata.GetMetadata<SkipChangeLimitAttribute>() != null)
            return null;
        return context.User.FindFirstValue(ClaimTypes.NameIdentifier) is { } userId ? "changes:" + userId : null;
    }

    private static string UserOrIp(HttpContext context) =>
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) is { } userId ? "user:" + userId : Ip(context);

    private static string Capitalize(string policy) => char.ToUpperInvariant(policy[0]) + policy[1..];
}
