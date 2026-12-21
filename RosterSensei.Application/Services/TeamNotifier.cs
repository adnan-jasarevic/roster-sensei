using System.Globalization;
using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;

namespace RosterSensei.Application.Services;

public class TeamNotifier : ITeamNotifier
{
    // Names in the data are cut to this, so a notification always fits NotificationLimits.MaxDataLength,
    // even when every character is written out as a \u escape.
    private const int MaxNameLength = 60;

    private readonly INotificationRepository _notifications;
    private readonly TimeProvider _time;

    public TeamNotifier(INotificationRepository notifications, TimeProvider time)
    {
        _notifications = notifications;
        _time = time;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    // One per event or match for moves and cancellations: moving it again, or then cancelling it, brings the
    // same notification back as new with the latest news instead of piling up.
    public static string EventChangedKey(int eventId) => $"event-changed:{eventId}";
    public static string MatchChangedKey(int matchId) => $"match-changed:{matchId}";
    public static string MatchResultKey(int matchId) => $"match-result:{matchId}";
    public static string LineupKey(int matchId) => $"match-lineup:{matchId}";

    // Only what's still ahead is news: logging or tidying up past events tells nobody anything.
    public async Task EventAddedAsync(string actorUserId, TeamEvent teamEvent)
    {
        if (teamEvent.EndTime <= Now)
            return;
        await SendAsync(teamEvent.TeamId, actorUserId, NotificationType.EventScheduled, await EventDataAsync(teamEvent));
    }

    public async Task EventEditedAsync(string actorUserId, TeamEvent teamEvent, DateTime previousStart, DateTime previousEnd)
    {
        if (teamEvent.StartTime == previousStart && teamEvent.EndTime == previousEnd)
            return;
        if (teamEvent.EndTime <= Now && previousEnd <= Now)
            return;

        var data = await EventDataAsync(teamEvent);
        data["previousStart"] = Time(previousStart);
        await SendAsync(teamEvent.TeamId, actorUserId, NotificationType.EventMoved, data, EventChangedKey(teamEvent.Id));
    }

    public async Task EventDeletedAsync(string actorUserId, TeamEvent teamEvent)
    {
        if (teamEvent.EndTime <= Now)
            return;
        await SendAsync(teamEvent.TeamId, actorUserId, NotificationType.EventCancelled, await EventDataAsync(teamEvent), EventChangedKey(teamEvent.Id));
    }

    public async Task MatchSavedAsync(string actorUserId, MatchBefore? before, Match match)
    {
        if (match.TeamId is not { } teamId)
            return;

        var now = Now;
        switch (match.Status)
        {
            case MatchStatus.Finished:
                if (before?.Status != MatchStatus.Finished)
                {
                    var data = MatchData(match);
                    data["score"] = match.FinalScore ?? string.Empty;
                    data["outcome"] = match.Outcome?.ToString() ?? string.Empty;
                    await SendAsync(teamId, actorUserId, NotificationType.MatchResult, data, MatchResultKey(match.Id));
                }
                break;

            case MatchStatus.Cancelled:
                if (before?.Status == MatchStatus.Scheduled && before.ScheduledDate > now)
                    await SendAsync(teamId, actorUserId, NotificationType.MatchCancelled, MatchData(match), MatchChangedKey(match.Id));
                break;

            case MatchStatus.Scheduled:
                // Players new in the lineup hear about it once: the lineup notification also says when and against whom.
                var told = new HashSet<string>();
                var upcoming = match.ScheduledDate > now;
                var newcomers = match.Participations.Select(p => p.UserId).Where(id => before == null || !before.Lineup.Contains(id)).ToHashSet();
                if (upcoming && newcomers.Count > 0)
                    told = await SendAsync(teamId, actorUserId, NotificationType.LineupAdded, MatchData(match), LineupKey(match.Id), only: newcomers);

                if (before?.Status != MatchStatus.Scheduled)
                {
                    // New, or back on after being cancelled or finished.
                    if (upcoming)
                        await SendAsync(teamId, actorUserId, NotificationType.MatchScheduled, MatchData(match), except: told);
                }
                else if (before.ScheduledDate != match.ScheduledDate && (upcoming || before.ScheduledDate > now))
                {
                    var data = MatchData(match);
                    data["previousDate"] = Time(before.ScheduledDate);
                    await SendAsync(teamId, actorUserId, NotificationType.MatchMoved, data, MatchChangedKey(match.Id));
                }
                break;
        }
    }

    // Returns who it was sent to.
    private async Task<HashSet<string>> SendAsync(int teamId, string actorUserId, NotificationType type, Dictionary<string, string> data,
        string? key = null, IReadOnlySet<string>? only = null, IReadOnlySet<string>? except = null)
    {
        var recipients = (await _notifications.GetRecipientsAsync(teamId, type.CategoryOf()))
            .Where(id => id != actorUserId && (only == null || only.Contains(id)) && (except == null || !except.Contains(id)))
            .ToHashSet();
        if (recipients.Count == 0)
            return recipients;

        data["by"] = Clip(await _notifications.GetUsernameAsync(actorUserId));
        await _notifications.AddForUsersAsync(recipients, new Notification
        {
            TeamId = teamId,
            Type = type,
            Key = key,
            Data = NotificationData.Write(data),
            CreatedAt = Now
        });
        return recipients;
    }

    private async Task<Dictionary<string, string>> EventDataAsync(TeamEvent teamEvent)
    {
        // An event without a title shows its type's name, like the calendar does.
        var title = string.IsNullOrWhiteSpace(teamEvent.Title)
            ? await _notifications.GetEventTypeNameAsync(teamEvent.TeamId, teamEvent.EventTypeId)
            : teamEvent.Title;
        return new()
        {
            ["eventId"] = teamEvent.Id.ToString(CultureInfo.InvariantCulture),
            ["title"] = Clip(title),
            ["start"] = Time(teamEvent.StartTime),
            ["end"] = Time(teamEvent.EndTime)
        };
    }

    private static Dictionary<string, string> MatchData(Match match) => new()
    {
        ["matchId"] = match.Id.ToString(CultureInfo.InvariantCulture),
        ["opponent"] = Clip(match.OpponentName),
        ["matchType"] = match.Type.ToString(),
        ["date"] = Time(match.ScheduledDate)
    };

    // UTC, so the browser shows it in the reader's own time zone.
    private static string Time(DateTime value) =>
        DateTime.SpecifyKind(value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value, DateTimeKind.Utc)
            .ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string Clip(string? value)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.Length <= MaxNameLength)
            return text;
        // Never between the two halves of an emoji.
        var length = char.IsHighSurrogate(text[MaxNameLength - 2]) ? MaxNameLength - 2 : MaxNameLength - 1;
        return text[..length].TrimEnd() + "…";
    }
}
