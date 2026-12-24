using Sentry;
using Sentry.AspNetCore;
using Sentry.Extensibility;
using Sentry.Extensions.Logging;

namespace RosterSensei.Api.Hosting;

// Crash reports to Sentry. Off unless Sentry:Dsn is set (Sentry__Dsn on the server).
// Only errors are sent: unhandled exceptions and anything logged at Error or above, which includes the
// 500s caught by GlobalExceptionHandler and failures in the background jobs. No performance tracing,
// to stay well inside the free plan.
//
// Reports carry no personal data: no user, IP, headers, cookies, query strings or request bodies.
// The correlation ID is kept so a report can be matched with the Render logs.
public static class ErrorReporting
{
    public static bool IsEnabled(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration["Sentry:Dsn"]);

    public static void AddErrorReporting(this WebApplicationBuilder builder)
    {
        if (!IsEnabled(builder.Configuration))
            return;

        builder.WebHost.UseSentry(options =>
        {
            options.Dsn = builder.Configuration["Sentry:Dsn"];
            options.Environment = builder.Environment.EnvironmentName.ToLowerInvariant();
            options.SendDefaultPii = false;
            options.MaxRequestBodySize = RequestSize.None;
            options.TracesSampleRate = 0;
            options.AutoSessionTracking = false;
            options.SampleRate = builder.Configuration.GetValue("Sentry:SampleRate", 1.0f);
            options.MinimumEventLevel = LogLevel.Error;
            // Information-level request logs carry user IDs; only warnings and up go along as breadcrumbs.
            options.MinimumBreadcrumbLevel = LogLevel.Warning;
            options.AddLogEntryFilter((category, _, _, exception) => IsIgnoredLogEntry(category, exception));
            options.ServerName = string.Empty;
            options.SetBeforeSend(Scrub);
            options.SetBeforeBreadcrumb(Scrub);
        });
    }

    public static bool IsIgnoredLogEntry(string category, Exception? exception) =>
        // EF Core logs its own error for a failed query or connection, which then reaches GlobalExceptionHandler
        // too, so it would show up twice. Retried connection failures would also be reported while nothing broke.
        category.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
        // The sign-in check on each request (does the account still exist?) is cancelled when the browser gives
        // up on the request. The handler logs that as an error before GlobalExceptionHandler answers it as a 499.
        || (category.StartsWith("Microsoft.AspNetCore.Authentication", StringComparison.Ordinal)
            && exception is OperationCanceledException);

    public static SentryEvent Scrub(SentryEvent sentryEvent)
    {
        sentryEvent.User = new SentryUser();
        sentryEvent.ServerName = null;

        var request = sentryEvent.Request;
        request.Headers.Clear();
        request.Cookies = null;
        request.QueryString = null;
        request.Data = null;
        request.Env.Clear();
        request.Url = WithoutQuery(request.Url);

        return sentryEvent;
    }

    public static Breadcrumb Scrub(Breadcrumb breadcrumb)
    {
        // Runs as the breadcrumb is added, so the new one's timestamp is the same moment.
        // HTTP client breadcrumbs (Steam, OpenID checks) can have tokens in the query string.
        if (breadcrumb.Data is null || !breadcrumb.Data.TryGetValue("url", out var url))
            return breadcrumb;

        var data = breadcrumb.Data.ToDictionary(pair => pair.Key, pair => pair.Value);
        data["url"] = WithoutQuery(url) ?? string.Empty;
        return new Breadcrumb(breadcrumb.Message ?? string.Empty, breadcrumb.Type ?? string.Empty, data,
            breadcrumb.Category, breadcrumb.Level);
    }

    // Without the secret of a calendar or invite link either.
    public static string? WithoutQuery(string? url)
    {
        if (string.IsNullOrEmpty(url))
            return url;

        var end = url.IndexOfAny(['?', '#']);
        return LogPath.HideSecrets(end < 0 ? url : url[..end]);
    }
}
