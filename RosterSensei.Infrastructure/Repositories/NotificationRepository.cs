using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using RosterSensei.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace RosterSensei.Infrastructure.Repositories;

public class NotificationRepository : INotificationRepository
{
    private readonly AppDbContext _context;

    public NotificationRepository(AppDbContext context)
    {
        _context = context;
    }

    // Not dismissed, and not about a team the user has left.
    private IQueryable<Notification> Visible(string userId) =>
        _context.Notifications.Where(n =>
            n.UserId == userId
            && n.DismissedAt == null
            && (n.TeamId == null || _context.TeamMembers.Any(m => m.TeamId == n.TeamId && m.UserId == userId)));

    public async Task<List<(Notification Notification, string? TeamName)>> GetForUserAsync(string userId, int max, CancellationToken cancellationToken = default)
    {
        var rows = await Visible(userId)
            .AsNoTracking()
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.Id)
            .Take(max)
            .Select(n => new { Notification = n, TeamName = n.Team != null ? n.Team.Name : null })
            .ToListAsync(cancellationToken);

        return rows.Select(r => (r.Notification, r.TeamName)).ToList();
    }

    public Task<int> CountUnreadAsync(string userId, CancellationToken cancellationToken = default) =>
        Visible(userId).CountAsync(n => n.ReadAt == null, cancellationToken);

    public async Task<bool> MarkReadAsync(string userId, int notificationId, DateTime now)
    {
        var updated = await _context.Notifications
            .Where(n => n.Id == notificationId && n.UserId == userId && n.DismissedAt == null && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now));
        if (updated == 1)
            return true;

        // Already read is fine; only a missing or dismissed one is an error.
        return await _context.Notifications.AnyAsync(n => n.Id == notificationId && n.UserId == userId && n.DismissedAt == null);
    }

    public Task MarkAllReadAsync(string userId, DateTime now) =>
        _context.Notifications
            .Where(n => n.UserId == userId && n.DismissedAt == null && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now));

    public async Task<bool> DismissAsync(string userId, int notificationId, DateTime now)
    {
        var updated = await _context.Notifications
            .Where(n => n.Id == notificationId && n.UserId == userId && n.DismissedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.DismissedAt, now)
                .SetProperty(n => n.ReadAt, n => n.ReadAt ?? now));
        return updated == 1;
    }

    public async Task<HashSet<(string UserId, string Key)>> GetExistingKeysAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default)
    {
        var rows = await _context.Notifications
            .Where(n => n.Key != null && keys.Contains(n.Key))
            .Select(n => new { n.UserId, Key = n.Key! })
            .ToListAsync(cancellationToken);

        return rows.Select(r => (r.UserId, r.Key)).ToHashSet();
    }

    public async Task<bool> AddOnceAsync(Notification notification)
    {
        _context.Notifications.Add(notification);
        try
        {
            await _context.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException ex) when (!ex.IsConnectionFailure())
        {
            // The unique (UserId, Key) index: it was already sent, by an earlier pass or another API instance.
            _context.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task AddOrRenewAsync(Notification notification)
    {
        if (await RenewAsync(notification) == 1)
            return;

        _context.Notifications.Add(notification);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (!ex.IsConnectionFailure())
        {
            // Added by a simultaneous request: renew that one instead.
            _context.ChangeTracker.Clear();
            await RenewAsync(notification);
        }
    }

    public Task<int> DeleteOldAsync(DateTime readBefore, DateTime anyBefore, CancellationToken cancellationToken = default) =>
        _context.Notifications
            .Where(n => n.CreatedAt < anyBefore || (n.CreatedAt < readBefore && (n.ReadAt != null || n.DismissedAt != null)))
            .ExecuteDeleteAsync(cancellationToken);

    public async Task AddForUsersAsync(IReadOnlyCollection<string> userIds, Notification notification)
    {
        var fresh = userIds.Distinct().ToList();
        if (fresh.Count == 0)
            return;

        if (notification.Key != null)
        {
            // Checked and renewed first, so the insert below never runs into the unique key: inside a
            // transaction a refused insert would undo the change the notification is about.
            var existing = await _context.Notifications
                .Where(n => n.Key == notification.Key && fresh.Contains(n.UserId))
                .Select(n => n.UserId)
                .ToListAsync();
            if (existing.Count > 0)
            {
                await _context.Notifications
                    .Where(n => n.Key == notification.Key && existing.Contains(n.UserId))
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(n => n.Type, notification.Type)
                        .SetProperty(n => n.TeamId, notification.TeamId)
                        .SetProperty(n => n.Data, notification.Data)
                        .SetProperty(n => n.CreatedAt, notification.CreatedAt)
                        .SetProperty(n => n.ReadAt, (DateTime?)null)
                        .SetProperty(n => n.DismissedAt, (DateTime?)null));
                fresh = fresh.Except(existing).ToList();
            }
        }

        _context.Notifications.AddRange(fresh.Select(userId => new Notification
        {
            UserId = userId,
            TeamId = notification.TeamId,
            Type = notification.Type,
            Data = notification.Data,
            Key = notification.Key,
            CreatedAt = notification.CreatedAt
        }));
        await _context.SaveChangesAsync();
    }

    public async Task<List<string>> GetRecipientsAsync(int teamId, NotificationCategory category)
    {
        var turnedOff = TurnedOff(category);
        return await _context.TeamMembers
            .Where(m => m.TeamId == teamId && !turnedOff.Any(s => s.UserId == m.UserId))
            .Select(m => m.UserId)
            .ToListAsync();
    }

    public Task<string?> GetUsernameAsync(string userId) =>
        _context.Users.Where(u => u.Id == userId).Select(u => u.UserName).FirstOrDefaultAsync();

    public Task<string?> GetEventTypeNameAsync(int teamId, int eventTypeId) =>
        _context.TeamEventTypes
            .Where(t => t.Id == eventTypeId && t.TeamId == teamId)
            .Select(t => (string?)t.Name)
            .FirstOrDefaultAsync();

    public Task<NotificationSettings?> GetSettingsAsync(string userId, CancellationToken cancellationToken = default) =>
        _context.NotificationSettings.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, cancellationToken);

    public async Task SaveSettingsAsync(NotificationSettings settings)
    {
        if (await UpdateSettingsAsync(settings) == 1)
            return;

        _context.NotificationSettings.Add(settings);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (!ex.IsConnectionFailure())
        {
            // Added by a simultaneous save of the same user: write over that one instead.
            _context.ChangeTracker.Clear();
            await UpdateSettingsAsync(settings);
        }
    }

    private Task<int> UpdateSettingsAsync(NotificationSettings settings) =>
        _context.NotificationSettings
            .Where(s => s.UserId == settings.UserId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.AvailabilityReminders, settings.AvailabilityReminders)
                .SetProperty(x => x.NewSchedule, settings.NewSchedule)
                .SetProperty(x => x.ScheduleChanges, settings.ScheduleChanges)
                .SetProperty(x => x.Results, settings.Results)
                .SetProperty(x => x.Lineups, settings.Lineups)
                .SetProperty(x => x.UpdatedAt, settings.UpdatedAt));

    // The settings of users who turned this kind off.
    private IQueryable<NotificationSettings> TurnedOff(NotificationCategory category) => category switch
    {
        NotificationCategory.AvailabilityReminders => _context.NotificationSettings.Where(s => !s.AvailabilityReminders),
        NotificationCategory.NewSchedule => _context.NotificationSettings.Where(s => !s.NewSchedule),
        NotificationCategory.ScheduleChanges => _context.NotificationSettings.Where(s => !s.ScheduleChanges),
        NotificationCategory.Results => _context.NotificationSettings.Where(s => !s.Results),
        NotificationCategory.Lineups => _context.NotificationSettings.Where(s => !s.Lineups),
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null)
    };

    public async Task<List<(int TeamId, string UserId)>> GetAllPlayersAsync(CancellationToken cancellationToken = default)
    {
        var turnedOff = TurnedOff(NotificationCategory.AvailabilityReminders);
        var rows = await _context.TeamMembers
            .Where(m => m.Role != TeamRole.Coach && !turnedOff.Any(s => s.UserId == m.UserId))
            .Select(m => new { m.TeamId, m.UserId })
            .ToListAsync(cancellationToken);

        return rows.Select(r => (r.TeamId, r.UserId)).ToList();
    }

    public Task<AvailabilityNudge?> GetNudgeAsync(int teamId, DateOnly weekStart, CancellationToken cancellationToken = default) =>
        _context.AvailabilityNudges
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.TeamId == teamId && n.WeekStart == weekStart, cancellationToken);

    public async Task<bool> TryClaimNudgeAsync(int teamId, DateOnly weekStart, string userId, DateTime now, DateTime notBefore)
    {
        // The time check is part of the update, so of two managers clicking at once only one gets a row back.
        var updated = await _context.AvailabilityNudges
            .Where(n => n.TeamId == teamId && n.WeekStart == weekStart && n.LastSentAt <= notBefore)
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.LastSentAt, now)
                .SetProperty(n => n.SentByUserId, userId));
        if (updated == 1)
            return true;

        if (await _context.AvailabilityNudges.AnyAsync(n => n.TeamId == teamId && n.WeekStart == weekStart))
            return false;

        _context.AvailabilityNudges.Add(new AvailabilityNudge { TeamId = teamId, WeekStart = weekStart, LastSentAt = now, SentByUserId = userId });
        try
        {
            await _context.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException ex) when (!ex.IsConnectionFailure())
        {
            // The first reminder for this week, sent by someone else at the same moment.
            _context.ChangeTracker.Clear();
            return false;
        }
    }

    private Task<int> RenewAsync(Notification notification) =>
        _context.Notifications
            .Where(n => n.UserId == notification.UserId && n.Key == notification.Key)
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.Type, notification.Type)
                .SetProperty(n => n.TeamId, notification.TeamId)
                .SetProperty(n => n.Data, notification.Data)
                .SetProperty(n => n.CreatedAt, notification.CreatedAt)
                .SetProperty(n => n.ReadAt, (DateTime?)null)
                .SetProperty(n => n.DismissedAt, (DateTime?)null));
}
