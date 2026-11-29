using System.Net;
using System.Net.Sockets;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace RosterSensei.Api.RateLimiting;

// Limits for the endpoints that can be hammered without a team: login and register per IP address,
// starting a Steam sign-in per account. Everything is kept in memory, so the counts reset when the API
// restarts and are not shared between instances. The numbers can be changed under "RateLimits".
public static class AuthRateLimits
{
    public const string Login = "login";
    public const string Register = "register";
    public const string SteamSignIn = "steam-sign-in";

    public sealed class Options
    {
        public int LoginPerMinute { get; set; } = 10;
        public int RegisterPerHour { get; set; } = 5;
        public int SteamSignInPerHour { get; set; } = 10;
    }

    public static IServiceCollection AddAuthRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection("RateLimits").Get<Options>() ?? new Options();

        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = (context, cancellationToken) => new ValueTask(
                context.HttpContext.Response.WriteAsJsonAsync(
                    new { message = "Too many attempts. Please wait a bit and try again." }, cancellationToken));

            limiter.AddPolicy(Login, http => Window(ClientAddress(http), options.LoginPerMinute, TimeSpan.FromMinutes(1)));
            limiter.AddPolicy(Register, http => Window(ClientAddress(http), options.RegisterPerHour, TimeSpan.FromHours(1)));
            // The endpoint requires sign-in, so the user ID is always there; the address is only a fallback.
            limiter.AddPolicy(SteamSignIn, http => Window(
                http.User.FindFirstValue(ClaimTypes.NameIdentifier) is { } userId ? "user:" + userId : ClientAddress(http),
                options.SteamSignInPerHour,
                TimeSpan.FromHours(1)));
        });

        return services;
    }

    // A sliding window doesn't allow a double burst around the edge of a window like a fixed one does.
    // The built-in partitioned limiter disposes a key's limiter once all its permits are back and it
    // has sat idle for a few seconds, so the per-address state doesn't grow forever.
    private static RateLimitPartition<string> Window(string key, int permits, TimeSpan window)
        => RateLimitPartition.GetSlidingWindowLimiter(key, _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = window,
            SegmentsPerWindow = 6,
            QueueLimit = 0,
            AutoReplenishment = true
        });

    // The address the request came from. One IPv6 user usually gets a whole /64, so IPv6 addresses are
    // grouped by that prefix; otherwise every address in it would get its own allowance.
    // Behind a reverse proxy this is the proxy's address unless forwarded headers are set up for it.
    internal static string ClientAddress(HttpContext http)
    {
        var address = http.Connection.RemoteIpAddress;
        if (address == null)
            return "ip:unknown";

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
}
