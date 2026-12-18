using RosterSensei.Domain.Entities;

namespace RosterSensei.Application.Interfaces;

// An event of a linked calendar, ready to save: Key is its ImportKey, Opponent the name a match would get.
public sealed record FeedEvent(string Key, string Title, string? Description, DateTime StartTime, DateTime EndTime, string Opponent);

public sealed record FeedSyncOutcome(int Added, int Updated, int Removed, int MatchesAdded, bool HitEventLimit, bool HitMatchLimit)
{
    public bool Changed => Added + Updated + Removed + MatchesAdded > 0;
}

public interface ICalendarFeedRepository
{
    Task<List<TeamCalendarFeed>> GetByTeamAsync(int teamId, CancellationToken cancellationToken = default);
    Task<TeamCalendarFeed?> GetByIdAsync(int teamId, int feedId);
    Task<int> CountAsync(int teamId);
    // Ids of the team's links with at least one event that starts after now.
    Task<HashSet<int>> GetWithUpcomingEventsAsync(int teamId, DateTime now, CancellationToken cancellationToken = default);

    // False when the event type was removed in the meantime.
    Task<bool> AddAsync(TeamCalendarFeed feed);

    // Saves name, type and the matches switch (and a new link when protectedUrl is set). The link's events
    // move to the new type too. False when the link or the type is gone.
    Task<bool> UpdateAsync(int teamId, int feedId, string name, int eventTypeId, bool createMatches, string? protectedUrl, string? urlHint);

    // Removes the link. keepEvents turns its events into normal events; otherwise they're deleted (the matches
    // it added stay, as they may have results). False when it was already gone.
    Task<bool> DeleteAsync(int teamId, int feedId, bool keepEvents);

    // Links of the team whose last sync started before dueBefore (or never ran).
    Task<List<int>> GetDueAsync(int teamId, DateTime dueBefore, CancellationToken cancellationToken = default);

    // Marks a sync as started, but only when no other sync started after dueBefore. Two requests racing for the
    // same link: one gets true, the other false.
    Task<bool> TryClaimAsync(int feedId, DateTime dueBefore, DateTime now);

    // Brings the link's events in line with what it holds now. New events are added (and a scheduled match for
    // upcoming ones when the link asks for it), changed ones updated, and upcoming ones no longer there removed,
    // cancelling their scheduled match. Past events that dropped out of the link stay as history.
    Task<FeedSyncOutcome?> ApplySyncAsync(int feedId, IReadOnlyList<FeedEvent> events, DateTime now, int maxEvents, int maxMatches);

    Task RecordResultAsync(int feedId, DateTime? syncedAt, string? error);
}
