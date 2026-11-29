using RosterSensei.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace RosterSensei.Infrastructure.Services;

// Every few minutes: sends the weekly availability reminders that are due and deletes old notifications.
// Running often only means a player's reminder goes out soon after Friday noon in their own time zone.
// Safe with several API instances and after restarts: each reminder has a key that is unique per player.
public sealed class AvailabilityReminderJob : BackgroundService
{
    public static readonly TimeSpan FirstRunDelay = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan Period = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;
    private readonly ILogger<AvailabilityReminderJob> _logger;

    public AvailabilityReminderJob(IServiceScopeFactory scopes, TimeProvider time, ILogger<AvailabilityReminderJob> logger)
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
            // A scope per pass, so the DbContext and its connection go back to the pool as soon as it ends.
            await using var scope = _scopes.CreateAsyncScope();
            var sent = await scope.ServiceProvider.GetRequiredService<IAvailabilityReminderService>().SendWeeklyRemindersAsync(stoppingToken);
            if (sent > 0)
                _logger.LogInformation("Sent {Count} availability reminders.", sent);

            var deleted = await scope.ServiceProvider.GetRequiredService<INotificationService>().DeleteOldAsync(stoppingToken);
            if (deleted > 0)
                _logger.LogDebug("Deleted {Count} old notifications.", deleted);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // A failed pass must not stop the job; the next one tries again.
            _logger.LogError(ex, "Availability reminders failed.");
        }
    }
}
