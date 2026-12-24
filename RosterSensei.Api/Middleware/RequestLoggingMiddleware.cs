using System;
using System.Diagnostics;
using System.Security.Claims;
using RosterSensei.Api.Hosting;

namespace RosterSensei.Api.Middleware;

// One structured log line per request: method, path (without the query string or a link's secret), status, time taken and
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
            var level = context.Request.Path.StartsWithSegments("/health") || context.Request.Path.StartsWithSegments("/api/health") ? LogLevel.Debug
                : status >= 500 ? LogLevel.Warning
                : LogLevel.Information;

            var method = SanitizeForLog(context.Request.Method);
            var path = LogPath.Of(context.Request);

            _logger.Log(level, "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs:0.0} ms (user {UserId})",
                method,
                path,
                status,
                elapsedMs,
                context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous");
        }
    }

    private static string SanitizeForLog(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value
            .Replace("\r\n", string.Empty, StringComparison.Ordinal)
            .Replace("\n", string.Empty, StringComparison.Ordinal)
            .Replace("\r", string.Empty, StringComparison.Ordinal);
    }
}
