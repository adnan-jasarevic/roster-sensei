using System.Diagnostics;
using System.Security.Claims;

namespace RosterSensei.Api.Middleware;

// One structured log line per request: method, path (without the query string), status, time taken and
// the user. Health probes are logged at Debug so they don't drown everything else.
public sealed class RequestLoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestLoggingMiddleware> _logger;

    public RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            await _next(context);
        }
        finally
        {
            var elapsedMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            var status = context.Response.StatusCode;
            var level = context.Request.Path.StartsWithSegments("/health") ? LogLevel.Debug
                : status >= 500 ? LogLevel.Warning
                : LogLevel.Information;

            _logger.Log(level, "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs:0.0} ms (user {UserId})",
                context.Request.Method,
                context.Request.Path.Value,
                status,
                elapsedMs,
                context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous");
        }
    }
}
