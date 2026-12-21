using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;

namespace RosterSensei.Application.Services;

// Reminds players (never coaches) to fill in their availability: once a week on its own, and when a
// manager asks from the Availability page.
public class AvailabilityReminderService : IAvailabilityReminderService
{
    // Players looked at per query in the weekly pass, to keep each query's list of IDs small.
    private const int UsersPerBatch = 500;

    private const string RemindForbiddenMessage = "Only the Owner, Captain, Officers and Coaches can remind players.";

    private static readonly string CooldownMessage =
        $"Players were already reminded about this week in the last {AvailabilityReminders.NudgeCooldown.TotalHours:0} hours.";

    private readonly INotificationRepository _notifications;
    private readonly IAvailabilityRepository _availability;
    private readonly ITeamRepository _teams;
    private readonly TimeProvider _time;

    public AvailabilityReminderService(INotificationRepository notifications, IAvailabilityRepository availability, ITeamRepository teams, TimeProvider time)
    {
        _notifications = notifications;
        _availability = availability;
        _teams = teams;
        _time = time;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public async Task<int> SendWeeklyRemindersAsync(CancellationToken cancellationToken = default)
    {
        var now = Now;
        var today = DateOnly.FromDateTime(now);
        var players = await _notifications.GetAllPlayersAsync(cancellationToken);
        var sent = 0;

        foreach (var batch in players.GroupBy(p => p.UserId).Chunk(UsersPerBatch))
        {
            var userIds = batch.Select(g => g.Key).ToList();
            // Overrides are stored by local date; the coming week is at most 9 days ahead in any zone.
            var availabilities = (await _availability.GetForUsersAsync(userIds, today.AddDays(-2), today.AddDays(16), cancellationToken))
                .ToDictionary(a => a.UserId);

            var due = new List<(int TeamId, string UserId, DateOnly Week)>();
            foreach (var user in batch)
            {
                availabilities.TryGetValue(user.Key, out var availability);
                // Someone who never saved availability has no time zone yet, so UTC decides their week.
                var zone = availability != null ? AvailabilityExpander.ZoneOf(availability) : TimeZoneInfo.Utc;
                var week = AvailabilityReminders.DueWeek(TimeZoneInfo.ConvertTimeFromUtc(now, zone));
                if (week == null || AvailabilityReminders.HasFilledIn(availability, week.Value))
                    continue;
                due.AddRange(user.Select(p => (p.TeamId, p.UserId, week.Value)));
            }
            if (due.Count == 0)
                continue;

            // A manager's reminder for the same week counts too, so nobody gets both.
            var keys = due.SelectMany(d => new[] { AvailabilityReminders.WeeklyKey(d.TeamId, d.Week), AvailabilityReminders.NudgeKey(d.TeamId, d.Week) })
                .Distinct()
                .ToList();
            var existing = await _notifications.GetExistingKeysAsync(keys, cancellationToken);

            foreach (var (teamId, userId, week) in due)
            {
                var key = AvailabilityReminders.WeeklyKey(teamId, week);
                if (existing.Contains((userId, key)) || existing.Contains((userId, AvailabilityReminders.NudgeKey(teamId, week))))
                    continue;

                // The unique key decides if another API instance got there first.
                if (await _notifications.AddOnceAsync(new Notification
                {
                    UserId = userId,
                    TeamId = teamId,
                    Type = NotificationType.AvailabilityReminder,
                    Key = key,
                    Data = NotificationData.Write(new() { ["weekStart"] = WeekText(week) }),
                    CreatedAt = now
                }))
                    sent++;
            }
        }
        return sent;
    }

    public async Task<Result<AvailabilityReminderStatusDto>> GetStatusAsync(string userId, int teamId, DateOnly weekStart, CancellationToken cancellationToken = default)
    {
        var error = await CheckAsync(userId, teamId, weekStart, cancellationToken);
        if (error != null)
            return Result<AvailabilityReminderStatusDto>.Failure(error.Value.Message, error.Value.Type);

        var (status, _) = await StatusAsync(userId, teamId, weekStart, cancellationToken);
        return Result<AvailabilityReminderStatusDto>.SuccessResult(status);
    }

    public async Task<Result<AvailabilityRemindersSentDto>> RemindAsync(string userId, int teamId, DateOnly weekStart)
    {
        var error = await CheckAsync(userId, teamId, weekStart);
        if (error != null)
            return Result<AvailabilityRemindersSentDto>.Failure(error.Value.Message, error.Value.Type);

        var (before, usernames) = await StatusAsync(userId, teamId, weekStart);
        // Whoever sends it doesn't remind themselves.
        var targets = before.Missing.Where(m => m.UserId != userId).ToList();
        if (targets.Count == 0)
            return Result<AvailabilityRemindersSentDto>.Failure(before.Missing.Count == 0
                ? "Every player has filled in this week."
                : "You're the only player who hasn't filled in this week.");
        if (before.NextAllowedAt != null)
            return Result<AvailabilityRemindersSentDto>.Failure(CooldownMessage);

        var now = Now;
        var sentBy = usernames.GetValueOrDefault(userId, string.Empty);

        // The claim and the reminders are saved together, and only while the sender is still a manager.
        var write = await _teams.WriteAsManagerAsync(teamId, userId, async () =>
        {
            if (!await _notifications.TryClaimNudgeAsync(teamId, weekStart, userId, now, now - AvailabilityReminders.NudgeCooldown))
                return (int?)null;

            // Players who turned availability reminders off don't get this one either.
            var allowed = (await _notifications.GetRecipientsAsync(teamId, NotificationCategory.AvailabilityReminders)).ToHashSet();
            var reminded = 0;
            foreach (var player in targets.Where(p => allowed.Contains(p.UserId)))
            {
                // One per player, team and week: a second reminder brings the first back as new instead of adding another.
                await _notifications.AddOrRenewAsync(new Notification
                {
                    UserId = player.UserId,
                    TeamId = teamId,
                    Type = NotificationType.AvailabilityNudge,
                    Key = AvailabilityReminders.NudgeKey(teamId, weekStart),
                    Data = NotificationData.Write(new() { ["weekStart"] = WeekText(weekStart), ["sentBy"] = sentBy }),
                    CreatedAt = now
                });
                reminded++;
            }
            return reminded;
        });
        if (!write.Done)
            return ManagerWriteResults.Failure<AvailabilityRemindersSentDto>(write.Outcome, RemindForbiddenMessage);
        if (write.Value is not { } remindedCount)
            return Result<AvailabilityRemindersSentDto>.Failure(CooldownMessage);

        var (after, _) = await StatusAsync(userId, teamId, weekStart);
        return Result<AvailabilityRemindersSentDto>.SuccessResult(new AvailabilityRemindersSentDto { Reminded = remindedCount, Status = after });
    }

    // Managers only, and only for a week that hasn't ended and isn't too far ahead.
    private async Task<(string Message, ErrorType Type)?> CheckAsync(string userId, int teamId, DateOnly weekStart, CancellationToken cancellationToken = default)
    {
        if (weekStart.DayOfWeek != DayOfWeek.Monday)
            return ("The week must start on a Monday.", ErrorType.Validation);

        var member = await _teams.GetTeamMemberAsync(teamId, userId, cancellationToken);
        if (member == null || !member.CanManageTeam)
            return (RemindForbiddenMessage, ErrorType.Forbidden);

        // A day of slack either side of the UTC date, for every time zone's idea of "today".
        var today = DateOnly.FromDateTime(Now);
        if (weekStart.AddDays(7) < today.AddDays(-1))
            return ("That week is over.", ErrorType.Validation);
        if (weekStart > today.AddDays(AvailabilityReminders.MaxDaysAhead))
            return ("That week is too far ahead.", ErrorType.Validation);
        return null;
    }

    private async Task<(AvailabilityReminderStatusDto Status, Dictionary<string, string> Usernames)> StatusAsync(string userId, int teamId, DateOnly weekStart, CancellationToken cancellationToken = default)
    {
        var members = await _teams.GetTeamMembersWithUserDetailsAsync(teamId, cancellationToken);
        var usernames = members.ToDictionary(m => m.Member.UserId, m => m.Username);
        var players = members.Where(m => m.Member.Role.CanPlay()).ToList();

        var availabilities = (await _availability.GetForUsersAsync(
                players.Select(p => p.Member.UserId).ToList(), weekStart, weekStart.AddDays(6), cancellationToken))
            .ToDictionary(a => a.UserId);

        var nudge = await _notifications.GetNudgeAsync(teamId, weekStart, cancellationToken);
        var nextAllowed = nudge?.LastSentAt + AvailabilityReminders.NudgeCooldown;

        var missing = players
            .Where(p => !AvailabilityReminders.HasFilledIn(availabilities.GetValueOrDefault(p.Member.UserId), weekStart))
            .OrderBy(p => p.Username, StringComparer.OrdinalIgnoreCase)
            .Select(p => new AvailabilityReminderPlayerDto { UserId = p.Member.UserId, Username = p.Username })
            .ToList();

        return (new AvailabilityReminderStatusDto
        {
            WeekStart = weekStart,
            Missing = missing,
            OthersMissing = missing.Count(m => m.UserId != userId),
            LastSentAt = nudge?.LastSentAt,
            LastSentBy = nudge == null ? null : usernames.GetValueOrDefault(nudge.SentByUserId),
            NextAllowedAt = nextAllowed > Now ? nextAllowed : null
        }, usernames);
    }

    private static string WeekText(DateOnly week) => week.ToString("yyyy-MM-dd");
}
