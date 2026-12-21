using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;

namespace RosterSensei.Application.Services;

// A player's private calendar link: a calendar app subscribes to it and shows the events and matches of every
// team the player is in. The token has the same shape as an invite link's, and is checked the same way.
public class CalendarSubscriptionService : ICalendarSubscriptionService
{
    // What the calendar covers, around today. Enough history to look back on last month, and far enough ahead
    // for anything a team plans.
    public static readonly TimeSpan LookBack = TimeSpan.FromDays(30);
    public static readonly TimeSpan LookAhead = TimeSpan.FromDays(365);

    // Same as on the calendar page: a recorded match lasts about this long.
    private static readonly TimeSpan MatchDuration = TimeSpan.FromHours(2);

    // Same as on the calendar page: a recorded match that starts during one of these takes its place.
    private static readonly HashSet<EventTypePreset> ReplacedByRecordedMatch = [EventTypePreset.Scrim, EventTypePreset.OfficialMatch];

    private readonly ICalendarSubscriptionRepository _repository;
    private readonly ICalendarTokenProtector _protector;
    private readonly TimeProvider _time;

    public CalendarSubscriptionService(ICalendarSubscriptionRepository repository, ICalendarTokenProtector protector, TimeProvider time)
    {
        _repository = repository;
        _protector = protector;
        _time = time;
    }

    public async Task<Result<CalendarSubscriptionDto>> GetAsync(string userId, CancellationToken cancellationToken = default)
    {
        var subscription = await _repository.GetAsync(userId, cancellationToken);
        // A link whose token can't be read back (the encryption keys were lost) shows as no link; making a new
        // one fixes it.
        var token = subscription == null ? null : _protector.Unprotect(subscription.ProtectedToken);
        return Result<CalendarSubscriptionDto>.SuccessResult(token == null
            ? new CalendarSubscriptionDto()
            : new CalendarSubscriptionDto { Token = token, CreatedAt = subscription!.CreatedAt });
    }

    public async Task<Result<CalendarSubscriptionDto>> ResetAsync(string userId)
    {
        var token = InviteToken.New();
        var now = _time.GetUtcNow().UtcDateTime;
        if (!await _repository.SaveAsync(userId, InviteToken.Hash(token), _protector.Protect(token), now))
            return Result<CalendarSubscriptionDto>.NotFound("User not found.");

        return Result<CalendarSubscriptionDto>.SuccessResult(new CalendarSubscriptionDto { Token = token, CreatedAt = now });
    }

    public async Task<Result<string>> TurnOffAsync(string userId)
    {
        await _repository.DeleteAsync(userId);
        return Result<string>.SuccessResult("Your calendar link is turned off.");
    }

    public async Task<string?> GetCalendarAsync(string token, CancellationToken cancellationToken = default)
    {
        if (!InviteToken.IsWellFormed(token))
            return null;
        var userId = await _repository.FindUserIdAsync(InviteToken.Hash(token), cancellationToken);
        if (userId == null)
            return null;

        var now = _time.GetUtcNow().UtcDateTime;
        var data = await _repository.GetCalendarAsync(userId, now - LookBack, now + LookAhead, cancellationToken);
        return IcsWriter.Write(CalendarName(data.Teams), Events(data), now);
    }

    private static string CalendarName(IReadOnlyList<SubscriptionTeam> teams) =>
        teams.Count == 1 ? $"{teams[0].Name} (Roster Sensei)" : "Roster Sensei";

    // The same events the team calendar page shows. With more than one team, each title starts with its team.
    internal static IEnumerable<IcsEvent> Events(SubscriptionCalendarData data)
    {
        var teams = data.Teams.ToDictionary(t => t.Id);
        string Titled(int teamId, string title) =>
            teams.Count > 1 && teams.TryGetValue(teamId, out var team) ? $"{team.Name}: {title}" : title;
        bool OnOffDay(int teamId, DateTime start, DateTime end) =>
            data.OffDays.Any(d => d.TeamId == teamId && d.StartTime < end && d.EndTime > start);

        var matches = data.Matches
            .Where(m => teams.TryGetValue(m.TeamId, out var team) && team.HasRecordedMatchType)
            .ToList();

        var replaced = new Dictionary<int, SubscriptionEvent>();
        foreach (var e in data.Events)
        {
            if (e.TypePreset is not { } preset || !ReplacedByRecordedMatch.Contains(preset))
                continue;
            var match = matches.FirstOrDefault(m => m.TeamId == e.TeamId && m.ScheduledDate >= e.StartTime && m.ScheduledDate < e.EndTime);
            if (match != null)
                replaced[e.Id] = e;
        }

        foreach (var e in data.Events)
        {
            if (replaced.ContainsKey(e.Id))
                continue;
            var cancelled = OnOffDay(e.TeamId, e.StartTime, e.EndTime);
            var title = string.IsNullOrWhiteSpace(e.Title) ? e.TypeName : e.Title;
            yield return new IcsEvent(
                $"event-{e.Id}@rostersensei",
                Titled(e.TeamId, cancelled ? $"Cancelled: {title}" : title),
                cancelled ? JoinLines("Cancelled: the team has an off day.", e.Description) : e.Description,
                e.StartTime, e.EndTime, e.Version, cancelled);
        }

        foreach (var m in matches)
        {
            var score = m.FinalScore == null ? string.Empty : $" ({m.FinalScore})";
            var kind = m.Type == MatchKind.Official ? "Official match" : "Scrim";
            yield return new IcsEvent(
                $"match-{m.Id}@rostersensei",
                Titled(m.TeamId, $"vs {m.OpponentName}{score}"),
                string.IsNullOrWhiteSpace(m.Tournament) ? kind : $"{kind}, {m.Tournament}",
                m.ScheduledDate, m.ScheduledDate + MatchDuration, m.Version, Cancelled: false);
        }
    }

    private static string JoinLines(string first, string? second) =>
        string.IsNullOrWhiteSpace(second) ? first : $"{first}\n\n{second}";
}
