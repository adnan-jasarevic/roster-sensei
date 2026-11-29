using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RosterSensei.Infrastructure.Repositories;

namespace RosterSensei.Infrastructure.Services;

// Deletes expired refresh tokens once an hour. Safe with several API instances: each pass is one delete.
public sealed class RefreshTokenCleanupService : BackgroundService
{
    public static readonly TimeSpan FirstRunDelay = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan Period = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;
    private readonly ILogger<RefreshTokenCleanupService> _logger;

    public RefreshTokenCleanupService(IServiceScopeFactory scopes, TimeProvider time, ILogger<RefreshTokenCleanupService> logger)
    {
        _scopes = scopes;
        _time = time;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(FirstRunDelay, _time, stoppingToken);
            using var timer = new PeriodicTimer(Period, _time);
            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The API is shutting down.
        }
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var deleted = await scope.ServiceProvider.GetRequiredService<RefreshTokenStore>().DeleteExpiredAsync(stoppingToken);
            if (deleted > 0)
                _logger.LogInformation("Deleted {Count} expired refresh tokens.", deleted);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // The next pass tries again.
            _logger.LogError(ex, "Refresh token cleanup failed.");
        }
    }
}
