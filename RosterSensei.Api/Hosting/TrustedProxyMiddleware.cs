using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace RosterSensei.Api.Hosting;

// For hosting behind the Cloudflare Pages proxy (deploy/cloudflare). The proxy forwards /api/* to the API's
// public address and adds two headers: the shared secret from TrustedProxy:Secret, and the visitor's IP
// (Cloudflare's CF-Connecting-IP). Requests that skip the proxy and call the API's own address directly are
// answered with 404, so nobody can bypass it or pick their own IP for the rate limits.
// Only /health itself stays open, for the host's health checks. /health/ready needs the secret too: it connects
// to the database, so anyone calling it in a loop would keep Neon awake. Off when TrustedProxy:Secret is empty.
public sealed class TrustedProxyMiddleware
{
    public const string SecretHeader = "X-Proxy-Secret";
    public const string ClientIpHeader = "X-Client-IP";

    private readonly RequestDelegate _next;
    private readonly byte[] _secret;

    public TrustedProxyMiddleware(RequestDelegate next, IConfiguration configuration)
    {
        _next = next;
        _secret = Encoding.UTF8.GetBytes(configuration["TrustedProxy:Secret"] ?? "");
    }

    public static bool IsEnabled(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration["TrustedProxy:Secret"]);

    public Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.Equals("/health", StringComparison.OrdinalIgnoreCase))
            return _next(context);

        var sent = Encoding.UTF8.GetBytes(context.Request.Headers[SecretHeader].ToString());
        if (!CryptographicOperations.FixedTimeEquals(sent, _secret))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        // Keep the secret out of anything further down that logs or echoes headers.
        context.Request.Headers.Remove(SecretHeader);

        if (IPAddress.TryParse(context.Request.Headers[ClientIpHeader].ToString(), out var clientIp))
            context.Connection.RemoteIpAddress = clientIp;

        // The proxy only takes HTTPS from browsers and calls the API over HTTPS; the host's own load balancer
        // hands the request on as plain HTTP.
        context.Request.Scheme = Uri.UriSchemeHttps;
        return _next(context);
    }
}
