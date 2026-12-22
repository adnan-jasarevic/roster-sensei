using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using RosterSensei.Application.Interfaces;
using RosterSensei.Application.Services;
using RosterSensei.Domain.Entities;
using RosterSensei.Infrastructure.Persistence;

namespace RosterSensei.Infrastructure.Repositories;

public class CalendarFeedRepository : ICalendarFeedRepository
{
    // A match is added for events that end after this long ago, so linking a calendar with years of history
    // doesn't fill the Matches page with old scrims waiting for a result.
    private static readonly TimeSpan MatchLookBack = TimeSpan.FromDays(7);

    private readonly AppDbContext _context;

    public CalendarFeedRepository(AppDbContext context)
    {
        _context = context;
    }

    public Task<List<TeamCalendarFeed>> GetByTeamAsync(int teamId, CancellationToken cancellationToken = default) =>
        _context.TeamCalendarFeeds.AsNoTracking()
            .Where(f => f.TeamId == teamId)
            .OrderBy(f => f.Id)
            .ToListAsync(cancellationToken);

    public Task<TeamCalendarFeed?> GetByIdAsync(int teamId, int feedId) =>
        _context.TeamCalendarFeeds.AsNoTracking().FirstOrDefaultAsync(f => f.Id == feedId && f.TeamId == teamId);

    public Task<int> CountAsync(int teamId) => _context.TeamCalendarFeeds.CountAsync(f => f.TeamId == teamId);

    public Task<HashSet<int>> GetWithUpcomingEventsAsync(int teamId, DateTime now, CancellationToken cancellationToken = default) =>
        _context.TeamEvents.AsNoTracking()
            .Where(e => e.TeamId == teamId && e.FeedId != null && e.StartTime > now)
            .Select(e => e.FeedId!.Value)
            .Distinct()
            .ToHashSetAsync(cancellationToken);

    public async Task<bool> AddAsync(TeamCalendarFeed feed)
    {
        _context.TeamCalendarFeeds.Add(feed);
        try
        {
            await _context.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException ex) when (!ex.IsConnectionFailure())
        {
            // The event type's foreign key: it was removed after the service checked it.
            _context.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<bool> UpdateAsync(int teamId, int feedId, string name, int eventTypeId, bool createMatches, string? protectedUrl, string? urlHint)
    {
        try
        {
            var updated = protectedUrl == null
                ? await _context.TeamCalendarFeeds
                    .Where(f => f.Id == feedId && f.TeamId == teamId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(f => f.Name, name)
                        .SetProperty(f => f.EventTypeId, eventTypeId)
                        .SetProperty(f => f.CreateMatches, createMatches))
                // A new link is synced on the next calendar visit.
                : await _context.TeamCalendarFeeds
                    .Where(f => f.Id == feedId && f.TeamId == teamId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(f => f.Name, name)
                        .SetProperty(f => f.EventTypeId, eventTypeId)
                        .SetProperty(f => f.CreateMatches, createMatches)
                        .SetProperty(f => f.ProtectedUrl, protectedUrl)
                        .SetProperty(f => f.UrlHint, urlHint!)
                        .SetProperty(f => f.LastAttemptAt, (DateTime?)null)
                        .SetProperty(f => f.LastError, (string?)null));
            if (updated == 0)
                return false;

            await _context.TeamEvents
                .Where(e => e.TeamId == teamId && e.FeedId == feedId && e.EventTypeId != eventTypeId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.EventTypeId, eventTypeId)
                    .SetProperty(e => e.Version, e => e.Version + 1));
            return true;
        }
        catch (Exception ex) when ((ex is DbUpdateException or DbException) && !ex.IsConnectionFailure())
        {
            // The new type was removed in the meantime.
            return false;
        }
    }

    public async Task<bool> DeleteAsync(int teamId, int feedId, bool keepEvents)
    {
        if (!keepEvents)
        {
            await _context.TeamEvents
                .Where(e => e.TeamId == teamId && e.FeedId == feedId)
                .ExecuteDeleteAsync();
        }
        // Kept events lose the link through the foreign key's SET NULL.
        var deleted = await _context.TeamCalendarFeeds
            .Where(f => f.Id == feedId && f.TeamId == teamId)
            .ExecuteDeleteAsync();
        return deleted == 1;
    }

    public Task<List<int>> GetDueAsync(int teamId, DateTime dueBefore, CancellationToken cancellationToken = default) =>
        _context.TeamCalendarFeeds.AsNoTracking()
            .Where(f => f.TeamId == teamId && (f.LastAttemptAt == null || f.LastAttemptAt < dueBefore))
            .OrderBy(f => f.Id)
            .Select(f => f.Id)
            .ToListAsync(cancellationToken);

    public async Task<bool> TryClaimAsync(int feedId, DateTime dueBefore, DateTime now)
    {
        // One conditional UPDATE: the database lets only one of two racing requests match the row.
        var claimed = await _context.TeamCalendarFeeds
            .Where(f => f.Id == feedId && (f.LastAttemptAt == null || f.LastAttemptAt < dueBefore))
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.LastAttemptAt, now));
        return claimed == 1;
    }

    public Task RecordResultAsync(int feedId, DateTime? syncedAt, string? error) =>
        syncedAt is { } at
            ? _context.TeamCalendarFeeds.Where(f => f.Id == feedId)
                .ExecuteUpdateAsync(s => s.SetProperty(f => f.LastSyncedAt, at).SetProperty(f => f.LastError, error))
            : _context.TeamCalendarFeeds.Where(f => f.Id == feedId)
                .ExecuteUpdateAsync(s => s.SetProperty(f => f.LastError, error));

    public Task<FeedSyncOutcome?> ApplySyncAsync(int feedId, IReadOnlyList<FeedEvent> events, DateTime now, int maxEvents, int maxMatches) =>
        _context.RunWithRetriesAsync(() => ApplySyncOnceAsync(feedId, events, now, maxEvents, maxMatches));

    private async Task<FeedSyncOutcome?> ApplySyncOnceAsync(int feedId, IReadOnlyList<FeedEvent> events, DateTime now, int maxEvents, int maxMatches)
    {
        _context.ChangeTracker.Clear();
        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            var feed = await _context.TeamCalendarFeeds.AsNoTracking().FirstOrDefaultAsync(f => f.Id == feedId);
            if (feed == null)
                return null;

            var existing = await _context.TeamEvents.Where(e => e.FeedId == feedId).ToListAsync();
            var byKey = existing.Where(e => e.ImportKey != null).ToDictionary(e => e.ImportKey!);
            var matchIds = existing.Where(e => e.MatchId != null).Select(e => e.MatchId!.Value).ToList();
            var matches = await _context.Matches.Where(m => matchIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id);

            var eventRoom = maxEvents - await _context.TeamEvents.CountAsync(e => e.TeamId == feed.TeamId);
            var matchRoom = feed.CreateMatches ? maxMatches - await _context.Matches.CountAsync(m => m.TeamId == feed.TeamId) : 0;
            int added = 0, updated = 0, removed = 0, matchesAdded = 0;
            bool hitEventLimit = false, hitMatchLimit = false;
            var opponents = new OpponentLinker(_context, feed.TeamId);
            var matchCutoff = now - MatchLookBack;
            var inFeed = new HashSet<string>(StringComparer.Ordinal);

            foreach (var item in events)
            {
                if (!inFeed.Add(item.Key))
                    continue;

                if (byKey.TryGetValue(item.Key, out var current))
                {
                    var opponentBefore = CalendarFeedService.OpponentFrom(current.Title);
                    var changed = current.Title != item.Title || current.Description != item.Description
                        || current.StartTime != item.StartTime || current.EndTime != item.EndTime
                        || current.EventTypeId != feed.EventTypeId;
                    if (changed)
                    {
                        current.Title = item.Title;
                        current.Description = item.Description;
                        current.StartTime = item.StartTime;
                        current.EndTime = item.EndTime;
                        current.EventTypeId = feed.EventTypeId;
                        current.Version++;
                        updated++;
                    }

                    if (current.MatchId is { } id && matches.TryGetValue(id, out var match))
                    {
                        // Follows the event while it's still only scheduled; once played or cancelled it's left alone.
                        // The opponent follows too, unless it's no longer the one the event gave it: then someone edited it.
                        if (match.Status == MatchStatus.Scheduled)
                        {
                            var (nameBefore, dateBefore) = (match.OpponentName, match.ScheduledDate);
                            if (nameBefore == opponentBefore || await opponents.IsAsync(match, opponentBefore))
                            {
                                match.OpponentName = item.Opponent;
                                await opponents.LinkAsync(match);
                            }
                            match.ScheduledDate = item.StartTime;
                            if (match.OpponentName != nameBefore || match.ScheduledDate != dateBefore)
                            {
                                match.Version++;
                                updated++;
                            }
                        }
                    }
                    else if (current.MatchId == null && feed.CreateMatches && item.EndTime > matchCutoff)
                    {
                        if (matchRoom > 0)
                        {
                            current.Match = await NewMatchAsync(opponents, feed.TeamId, item);
                            matchRoom--;
                            matchesAdded++;
                        }
                        else hitMatchLimit = true;
                    }
                    continue;
                }

                if (eventRoom <= 0)
                {
                    hitEventLimit = true;
                    continue;
                }
                eventRoom--;
                var teamEvent = new TeamEvent
                {
                    TeamId = feed.TeamId,
                    FeedId = feed.Id,
                    ImportKey = item.Key,
                    EventTypeId = feed.EventTypeId,
                    Title = item.Title,
                    Description = item.Description,
                    StartTime = item.StartTime,
                    EndTime = item.EndTime,
                    CreatedByUserId = feed.CreatedByUserId,
                    CreatedAt = now
                };
                if (feed.CreateMatches && item.EndTime > matchCutoff)
                {
                    if (matchRoom > 0)
                    {
                        teamEvent.Match = await NewMatchAsync(opponents, feed.TeamId, item);
                        matchRoom--;
                        matchesAdded++;
                    }
                    else hitMatchLimit = true;
                }
                _context.TeamEvents.Add(teamEvent);
                added++;
            }

            // Upcoming events that are gone from the link were cancelled or deleted there. Past ones stay:
            // some calendars only list what's coming up, and the history is worth keeping.
            foreach (var gone in existing.Where(e => e.ImportKey != null && !inFeed.Contains(e.ImportKey) && e.StartTime > now))
            {
                if (gone.MatchId is { } id && matches.TryGetValue(id, out var match) && match.Status == MatchStatus.Scheduled)
                {
                    match.Status = MatchStatus.Cancelled;
                    match.Notes ??= CancelledNote;
                    match.Version++;
                }
                _context.TeamEvents.Remove(gone);
                removed++;
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return new FeedSyncOutcome(added, updated, removed, matchesAdded, hitEventLimit, hitMatchLimit);
        }
        catch (DbUpdateException ex) when (!ex.IsConnectionFailure())
        {
            // The link was removed, its type changed, or a match was edited at the same moment. The next sync
            // picks it up again.
            _context.ChangeTracker.Clear();
            return null;
        }
    }

    // Says why a scheduled match turned cancelled on its own.
    public const string CancelledNote = "Cancelled in the linked calendar.";

    private static async Task<Match> NewMatchAsync(OpponentLinker opponents, int teamId, FeedEvent item)
    {
        var match = new Match
        {
            TeamId = teamId,
            OpponentName = item.Opponent,
            ScheduledDate = item.StartTime,
            Status = MatchStatus.Scheduled,
            Type = MatchKind.Scrim,
            CreatedAt = null
        };
        await opponents.LinkAsync(match);
        return match;
    }
}
