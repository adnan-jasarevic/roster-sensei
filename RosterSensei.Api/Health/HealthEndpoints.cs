using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using RosterSensei.Api.Hosting;
using RosterSensei.Infrastructure.Persistence;

namespace RosterSensei.Api.Health;

// /health answers as long as the process runs and has finished warming up after a start (liveness, see
// StartupWarmUp); /health/ready also needs the database (readiness).
// Neither needs a token, and neither says more than healthy or not. With TrustedProxy:Secret set, /health/ready
// answers only requests that carry the secret, because every call connects to the database.
// /api/health is the same liveness check under /api, where the web app (and the Pages proxy) can reach it,
// so the app can tell when the API is still starting up.
public static class HealthEndpoints
{
    public const string ReadyTag = "ready";

    public static IServiceCollection AddRosterSenseiHealthChecks(this IServiceCollection services)
    {
        services.AddHealthChecks()
            .AddCheck<StartupWarmUpHealthCheck>("startup", tags: [StartupWarmUpHealthCheck.Tag])
            .AddCheck<DatabaseHealthCheck>("database", tags: [ReadyTag]);
        return services;
    }

    public static void MapRosterSenseiHealthChecks(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = IsStartupCheck, ResultStatusCodes = StartupStatusCodes, ResponseWriter = WriteAsync })
            .AllowAnonymous()
            .DisableRateLimiting();
        app.MapHealthChecks("/api/health", new HealthCheckOptions { Predicate = IsStartupCheck, ResultStatusCodes = StartupStatusCodes, ResponseWriter = WriteAsync })
            .AllowAnonymous()
            .DisableRateLimiting();
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains(ReadyTag), ResponseWriter = WriteAsync })
            .AllowAnonymous()
            .DisableRateLimiting();
    }

    // A warming-up instance reports Degraded, which has to keep traffic away just like Unhealthy.
    private static readonly Dictionary<HealthStatus, int> StartupStatusCodes = new()
    {
        [HealthStatus.Healthy] = StatusCodes.Status200OK,
        [HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable,
        [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
    };

    private static bool IsStartupCheck(HealthCheckRegistration check) => check.Tags.Contains(StartupWarmUpHealthCheck.Tag);

    // { "status": "Healthy", "checks": { "database": "Healthy" } }. No exception messages: they could name servers.
    private static Task WriteAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";
        context.Response.Headers.CacheControl = "no-store";
        return context.Response.WriteAsync(JsonSerializer.Serialize(new
        {
            status = report.Status.ToString(),
            checks = report.Entries.ToDictionary(e => e.Key, e => e.Value.Status.ToString())
        }));
    }
}

public sealed class DatabaseHealthCheck : IHealthCheck
{
    private readonly AppDbContext _db;

    public DatabaseHealthCheck(AppDbContext db) => _db = db;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return await _db.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("Can't connect to the database.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("Can't connect to the database.", ex);
        }
    }
}
