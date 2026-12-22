using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using RosterSensei.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using System.Data.Common;

namespace RosterSensei.Infrastructure.Repositories;

public class MatchRepository : IMatchRepository
{
    private readonly AppDbContext _context;

    public MatchRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<Match> AddAsync(Match match)
    {
        await new OpponentLinker(_context, match.TeamId).LinkAsync(match);
        _context.Matches.Add(match);
        await _context.SaveChangesAsync();
        return match;
    }

    public async Task<bool> TryAddAsync(Match match)
    {
        try
        {
            await AddAsync(match);
            return true;
        }
        catch (DbUpdateException ex) when (!ex.IsConnectionFailure())
        {
            _context.ChangeTracker.Clear();
            return false;
        }
    }

    public Task<int> CountAsync(int teamId) =>
        _context.Matches.CountAsync(m => m.TeamId == teamId);

    public async Task<Match?> GetForEditAsync(int teamId, int matchId)
    {
        return await _context.Matches
            .Include(m => m.Maps)
            .Include(m => m.Participations)
            .Include(m => m.Coaches)
            .Include(m => m.DemoImports).ThenInclude(i => i.Players)
            .AsSplitQuery()
            .SingleOrDefaultAsync(m => m.Id == matchId && m.TeamId == teamId);
    }

    public Task<Match?> GetWithLineupAsync(int teamId, int matchId) =>
        _context.Matches
            .AsNoTracking()
            .Include(m => m.Participations)
            .SingleOrDefaultAsync(m => m.Id == matchId && m.TeamId == teamId);

    public async Task<bool> UpdateAsync(Match match, int expectedVersion)
    {
        if (match.OpponentId == null || _context.Entry(match).Property(m => m.OpponentName).IsModified)
            await new OpponentLinker(_context, match.TeamId).LinkAsync(match);

        // Demos whose map got another place in the series.
        var moved = _context.ChangeTracker.Entries<MatchDemoImport>()
            .Where(e => e.State == EntityState.Modified && e.Property(i => i.MapOrder).IsModified)
            .ToDictionary(e => e.Entity.Id, e => e.Property(i => i.MapOrder));
        return moved.Count == 0
            ? await SaveEditAsync(match, expectedVersion)
            : await _context.RunWithRetriesAsync(() => SaveEditWithMovedDemosAsync(match, expectedVersion, moved));
    }

    private async Task<bool> SaveEditAsync(Match match, int expectedVersion)
    {
        // The WHERE clause checks the version the user started from, not the one loaded by this request,
        // so changes saved between opening the form and pressing Save are caught too.
        _context.Entry(match).Property(m => m.Version).OriginalValue = expectedVersion;
        match.Version = expectedVersion + 1;
        try
        {
            await _context.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException ex) when (!ex.IsConnectionFailure())
        {
            // The UPDATE matched no row: someone changed or removed the match meanwhile. Includes a
            // lineup player added twice at once (refused by the unique index); nothing was saved.
            _context.ChangeTracker.Clear();
            return false;
        }
    }

    // Only one demo can be on each map, so two demos can't trade places in one go: the ones that move first
    // step aside to a place no map has (minus their old one), and the edit then puts them on their new one.
    private async Task<bool> SaveEditWithMovedDemosAsync(Match match, int expectedVersion, Dictionary<int, PropertyEntry<MatchDemoImport, int>> moved)
    {
        // Joins a manager write's transaction when there is one.
        await using var transaction = await _context.Database.BeginOrJoinTransactionAsync();

        // Takes the match's row lock until commit, and only when nobody changed the match meanwhile.
        var locked = await _context.Matches
            .Where(m => m.Id == match.Id && m.Version == expectedVersion)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.TeamId, m => m.TeamId));
        if (locked == 0)
        {
            _context.ChangeTracker.Clear();
            return false;
        }

        var movedIds = moved.Keys.ToList();
        Task<int> FlipAsync() => _context.MatchDemoImports
            .Where(i => movedIds.Contains(i.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.MapOrder, i => -i.MapOrder));

        await FlipAsync();
        foreach (var place in moved.Values)
            place.OriginalValue = -Math.Abs(place.OriginalValue);

        var saved = await SaveEditAsync(match, expectedVersion);
        // Nothing was saved, but the transaction may belong to the caller: put the demos back.
        if (!saved)
            await FlipAsync();
        if (transaction != null)
            await transaction.CommitAsync();
        return saved;
    }

    public async Task<List<Match>> GetMatchesByTeamIdAsync(int teamId, CancellationToken cancellationToken = default)
    {
        return await _context.Matches
            .Include(m => m.Maps)
            .Include(m => m.Participations)
            .Include(m => m.Coaches)
            .Include(m => m.DemoImports)
            .AsSplitQuery()
            .Where(m => m.TeamId == teamId)
            .OrderByDescending(m => m.ScheduledDate)
            .ToListAsync(cancellationToken);
    }

    public Task<LineupWriteOutcome> ReplaceLineupAsync(int teamId, int matchId, List<MatchParticipation> lineup, bool requireFinished = false) =>
        _context.RunWithRetriesAsync(() => ReplaceLineupOnceAsync(teamId, matchId, lineup, requireFinished));

    private async Task<LineupWriteOutcome> ReplaceLineupOnceAsync(int teamId, int matchId, List<MatchParticipation> lineup, bool requireFinished)
    {
        // Joins a manager write's transaction when there is one.
        await using var transaction = await _context.Database.BeginOrJoinTransactionAsync();
        try
        {
            // Writing the match row (to its own value) takes its row lock until commit, so two
            // replacements of the same lineup run one after the other and can't end in a mix of both.
            // Only the match row is locked, so reading lineups isn't blocked.
            var locked = await _context.Matches
                .Where(m => m.Id == matchId && m.TeamId == teamId)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.TeamId, m => m.TeamId));
            if (locked == 0)
                return LineupWriteOutcome.MatchNotFound;

            // Read under the row lock, so the status can't change between this check and the write.
            if (requireFinished && await _context.Matches.Where(m => m.Id == matchId).Select(m => m.Status).SingleAsync() != MatchStatus.Finished)
                return LineupWriteOutcome.MatchNotFinished;

            // New players must be members who aren't Coaches; players already in it keep their place.
            var userIds = lineup.Select(p => p.UserId).Distinct().ToList();
            var existing = await _context.Set<MatchParticipation>()
                .Where(p => p.MatchId == matchId && userIds.Contains(p.UserId))
                .Select(p => p.UserId)
                .ToListAsync();
            var newcomers = userIds.Except(existing).ToList();
            if (newcomers.Count > 0)
            {
                var roles = await _context.TeamMembers
                    .Where(tm => tm.TeamId == teamId && newcomers.Contains(tm.UserId))
                    .Select(tm => tm.Role)
                    .ToListAsync();
                if (roles.Count != newcomers.Count)
                    return LineupWriteOutcome.NotTeamMembers;
                if (roles.Any(r => !r.CanPlay()))
                    return LineupWriteOutcome.CoachInLineup;
            }

            await _context.Set<MatchParticipation>()
                .Where(p => p.MatchId == matchId)
                .ExecuteDeleteAsync();

            foreach (var player in lineup)
                player.MatchId = matchId;
            _context.Set<MatchParticipation>().AddRange(lineup);
            await _context.SaveChangesAsync();

            // The lineup is part of what a match edit sends back, so an edit opened before this change is refused.
            await _context.Matches
                .Where(m => m.Id == matchId)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Version, m => m.Version + 1));

            if (transaction != null)
                await transaction.CommitAsync();
            return LineupWriteOutcome.Done;
        }
        // A duplicate player (refused by the unique index), a deadlock or a serialization failure: nothing was saved.
        catch (Exception ex) when ((ex is DbUpdateException or DbException) && !ex.IsConnectionFailure())
        {
            _context.ChangeTracker.Clear();
            return LineupWriteOutcome.Conflict;
        }
    }

    public async Task<List<MapStatsDto>> GetMapStatsAsync(int teamId, MatchKind? type, CancellationToken cancellationToken = default)
    {
        var maps = _context.MatchMaps.Where(mm =>
            mm.Match.TeamId == teamId
            && mm.Match.Status == MatchStatus.Finished
            && mm.OurScore != null
            && mm.OpponentScore != null);

        if (type.HasValue)
            maps = maps.Where(mm => mm.Match.Type == type.Value);

        return await maps
            .GroupBy(mm => mm.MapName)
            .Select(g => new MapStatsDto
            {
                MapName = g.Key,
                Played = g.Count(),
                Wins = g.Count(mm => mm.OurScore > mm.OpponentScore),
                Losses = g.Count(mm => mm.OurScore < mm.OpponentScore),
                Draws = g.Count(mm => mm.OurScore == mm.OpponentScore),
                RoundsWon = g.Sum(mm => mm.OurScore!.Value),
                RoundsLost = g.Sum(mm => mm.OpponentScore!.Value)
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<OpeningCounts> GetOpeningCountsAsync(int teamId, MatchKind? type, CancellationToken cancellationToken = default)
    {
        var imports = _context.MatchDemoImports.Where(i => i.TeamId == teamId && i.Match.Status == MatchStatus.Finished);
        if (type.HasValue)
            imports = imports.Where(i => i.Match.Type == type.Value);

        var withRounds = await imports.CountAsync(i => i.RoundLog.Any(), cancellationToken);
        var without = await imports.CountAsync(i => !i.RoundLog.Any(), cancellationToken);

        var rounds = await _context.Set<DemoRound>()
            .Where(r => r.Opening != OpeningDuel.None && imports.Contains(r.MatchDemoImport))
            .GroupBy(r => new { r.MatchDemoImport.MapName, r.OurSideCt, r.Opening })
            .Select(g => new OpeningRoundCount(g.Key.MapName, g.Key.OurSideCt, g.Key.Opening, g.Count(), g.Count(r => r.Won)))
            .ToListAsync(cancellationToken);

        var players = await _context.Set<DemoPlayerStats>()
            .Where(p => p.OpeningKills != null && imports.Contains(p.MatchDemoImport))
            .GroupBy(p => p.UserId)
            .Select(g => new PlayerOpeningCount(g.Key, g.Sum(p => p.MatchDemoImport.Rounds), g.Sum(p => p.OpeningKills!.Value), g.Sum(p => p.FirstDeaths!.Value)))
            .ToListAsync(cancellationToken);

        return new OpeningCounts(withRounds, without, rounds, players);
    }

    public async Task<List<MapRoundLog>> GetRoundLogsAsync(int teamId, MatchKind? type, CancellationToken cancellationToken = default)
    {
        var imports = _context.MatchDemoImports.Where(i => i.TeamId == teamId && i.Match.Status == MatchStatus.Finished);
        if (type.HasValue)
            imports = imports.Where(i => i.Match.Type == type.Value);

        var rounds = await _context.Set<DemoRound>()
            .Where(r => imports.Contains(r.MatchDemoImport))
            .Select(r => new { r.MatchDemoImportId, r.MatchDemoImport.MapName, r.Number, r.OurSideCt, r.Won })
            .ToListAsync(cancellationToken);

        return rounds
            .GroupBy(r => r.MatchDemoImportId)
            .OrderBy(g => g.Key)
            .Select(g => new MapRoundLog(
                g.First().MapName,
                g.OrderBy(r => r.Number).Select(r => new LoggedRound(r.Number, r.OurSideCt, r.Won)).ToList()))
            .ToList();
    }
}
