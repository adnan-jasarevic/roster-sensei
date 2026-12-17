using System.Text.RegularExpressions;
using Sentry;

namespace RosterSensei.Api.Middleware;

// Gives every request a correlation ID: the caller's X-Correlation-ID when it's a sane value, otherwise a new
// one. It becomes HttpContext.TraceIdentifier, goes back in the response header and is on every log line
// written during the request.
public sealed partial class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-ID";

    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdMiddleware> _logger;

    public CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[HeaderName].ToString();
        var correlationId = SafeId().IsMatch(incoming) ? incoming : Guid.NewGuid().ToString("N");
        var correlationIdForLog = correlationId.Replace("\r", string.Empty).Replace("\n", string.Empty);

        context.TraceIdentifier = correlationId;
        // Lets a crash report be matched with the log lines of the same request. Does nothing when Sentry is off.
        SentrySdk.ConfigureScope(scope => scope.SetTag("correlation_id", correlationIdForLog));
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (_logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlationIdForLog }))
        {
            await _next(context);
        }
    }

    // Short and plain, so a caller can't put line breaks or huge values into the logs.
    [GeneratedRegex("^[A-Za-z0-9._:-]{1,64}$")]
    private static partial Regex SafeId();
}
