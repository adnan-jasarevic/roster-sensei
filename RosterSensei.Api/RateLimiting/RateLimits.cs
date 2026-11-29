using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using RosterSensei.Api.Middleware;

namespace RosterSensei.Api.RateLimiting;

// ASP.NET Core's rate limiter, configured from the RateLimiting section. Every limit is a fixed window of
// PermitLimit requests per WindowSeconds; a rejected request gets 429 with Retry-After.
// The counters live in memory, so with several API instances each one counts on its own.
public static class RateLimits
{
    // Per IP.
    public const string Login = "login";
    public const string Register = "register";
    public const string Refresh = "refresh";
    // Per signed-in user (per IP when there is none).
    public const string Steam = "steam";
    public const string Invites = "invites";

    private static readonly (string Policy, bool PerUser, int PermitLimit, int WindowSeconds)[] Defaults =
    [
        (Login, false, 10, 60),
        (Register, false, 10, 3600),
        (Refresh, false, 30, 60),
        (Steam, true, 10, 60),
        (Invites, true, 30, 60),
    ];

    public static IServiceCollection AddRosterSenseiRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("RateLimiting");
        // Off in the Testing environment (see ApiFactory); RateLimitTests switch it back on.
        var enabled = section.GetValue("Enabled", true);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                TimeSpan? retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) ? wait : null;
                var problem = ProblemResponses.TooManyRequests(context.HttpContext, retryAfter);
                await context.HttpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
            };

            foreach (var (policy, perUser, permitLimit, windowSeconds) in Defaults)
            {
                var limit = section.GetSection(Capitalize(policy));
                var permits = limit.GetValue("PermitLimit", permitLimit);
                var window = TimeSpan.FromSeconds(limit.GetValue("WindowSeconds", windowSeconds));
                options.AddPolicy(policy, context => enabled
                    ? RateLimitPartition.GetFixedWindowLimiter(perUser ? UserOrIp(context) : Ip(context), _ => Window(permits, window))
                    : RateLimitPartition.GetNoLimiter(string.Empty));
            }

            // A generous ceiling per IP on everything else, so one client can't flood the API.
            if (enabled)
            {
                var global = section.GetSection("Global");
                var permits = global.GetValue("PermitLimit", 600);
                var window = TimeSpan.FromSeconds(global.GetValue("WindowSeconds", 60));
                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    RateLimitPartition.GetFixedWindowLimiter(Ip(context), _ => Window(permits, window)));
            }
        });
        return services;
    }

    private static FixedWindowRateLimiterOptions Window(int permits, TimeSpan window) => new()
    {
        PermitLimit = permits,
        Window = window,
        QueueLimit = 0,
        AutoReplenishment = true
    };

    // Behind a proxy this is only the client's address when ForwardedHeaders is set up (see Program.cs).
    private static string Ip(HttpContext context) =>
        "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? IPAddress.None.ToString());

    private static string UserOrIp(HttpContext context) =>
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) is { } userId ? "user:" + userId : Ip(context);

    private static string Capitalize(string policy) => char.ToUpperInvariant(policy[0]) + policy[1..];
}
