using RosterSensei.Domain.Entities;

namespace RosterSensei.Application.Interfaces;

// A match as it was before an edit, to tell what the edit changed.
public sealed record MatchBefore(MatchStatus Status, DateTime ScheduledDate, IReadOnlySet<string> Lineup)
{
    public static MatchBefore Of(Match match) =>
        new(match.Status, match.ScheduledDate, match.Participations.Select(p => p.UserId).ToHashSet());
}

// Puts changes to a team's schedule and results in its members' bells. Each call runs inside the write it
// is about, so the notifications are saved together with the change, or not at all. Nobody is told about
// their own change, only members of the team hear about it, and kinds a member turned off are skipped.
// Changes from linked calendars never come through here (see CalendarFeedRepository.ApplySyncAsync).
public interface ITeamNotifier
{
    Task EventAddedAsync(string actorUserId, TeamEvent teamEvent);

    // previousStart and previousEnd: the event's times before the edit.
    Task EventEditedAsync(string actorUserId, TeamEvent teamEvent, DateTime previousStart, DateTime previousEnd);

    Task EventDeletedAsync(string actorUserId, TeamEvent teamEvent);

    // before is null for a new match.
    Task MatchSavedAsync(string actorUserId, MatchBefore? before, Match match);
}
