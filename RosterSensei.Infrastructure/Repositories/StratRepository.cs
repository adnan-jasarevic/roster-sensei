using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using RosterSensei.Application.Common;
using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;
using RosterSensei.Infrastructure.Persistence;

namespace RosterSensei.Infrastructure.Repositories;

public class StratRepository : IStratRepository
{
    private readonly AppDbContext _context;

    public StratRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<StratbookData> GetAsync(int teamId, CancellationToken cancellationToken = default)
    {
        var strats = await _context.Strats
            .AsNoTracking()
            .Where(s => s.TeamId == teamId)
            .Select(s => new { Strat = s, NoteCount = s.Notes.Count })
            .ToListAsync(cancellationToken);
        var roundTypes = await _context.StratRoundTypes
            .AsNoTracking()
            .Where(t => t.TeamId == teamId)
            .ToListAsync(cancellationToken);
        var positions = await _context.StratPositions
            .AsNoTracking()
            .Where(p => p.TeamId == teamId)
            .ToListAsync(cancellationToken);
        var players = await (
            from assignment in _context.StratAssignments.AsNoTracking()
            join user in _context.Users on assignment.UserId equals user.Id
            where assignment.TeamId == teamId
            select new StratPlayer(assignment.Side, assignment.Slot, assignment.UserId, user.UserName ?? DisplayName.Deleted))
            .ToListAsync(cancellationToken);
        return new StratbookData(strats.Select(s => (s.Strat, s.NoteCount)).ToList(), roundTypes, positions, players);
    }

    public async Task<List<StratNoteWithAuthor>?> GetNotesAsync(int teamId, int stratId, CancellationToken cancellationToken = default)
    {
        if (!await _context.Strats.AnyAsync(s => s.Id == stratId && s.TeamId == teamId, cancellationToken))
            return null;
        var notes = await NotesWithAuthors(_context.StratNotes.Where(n => n.StratId == stratId))
            .ToListAsync(cancellationToken);
        return notes.OrderBy(n => n.Note.CreatedAt).ThenBy(n => n.Note.Id).ToList();
    }

    public async Task<(StratWriteOutcome Outcome, int Id)> AddAsync(int teamId, Strat strat)
    {
        await LockTeamAsync(teamId);
        if (await _context.Strats.CountAsync(s => s.TeamId == teamId) >= StratLimits.MaxStrats)
            return (StratWriteOutcome.Full, 0);
        var roundType = await FindRoundTypeAsync(teamId, strat.RoundType);
        if (roundType == null)
            return (StratWriteOutcome.UnknownRoundType, 0);

        strat.TeamId = teamId;
        strat.RoundType = roundType;
        strat.CreatedAt = strat.UpdatedAt = DateTime.UtcNow;
        _context.Strats.Add(strat);
        await _context.SaveChangesAsync();
        return (StratWriteOutcome.Done, strat.Id);
    }

    public async Task<StratWriteOutcome> UpdateAsync(int teamId, int stratId, Strat values, int expectedVersion)
    {
        await LockTeamAsync(teamId);
        var strat = await _context.Strats.SingleOrDefaultAsync(s => s.Id == stratId && s.TeamId == teamId);
        if (strat == null)
            return StratWriteOutcome.NotFound;
        if (strat.Version != expectedVersion)
            return StratWriteOutcome.Conflict;
        var roundType = await FindRoundTypeAsync(teamId, values.RoundType);
        if (roundType == null)
            return StratWriteOutcome.UnknownRoundType;

        strat.MapName = values.MapName;
        strat.Side = values.Side;
        strat.RoundType = roundType;
        strat.Name = values.Name;
        strat.Position1 = values.Position1;
        strat.Position2 = values.Position2;
        strat.Position3 = values.Position3;
        strat.Position4 = values.Position4;
        strat.Position5 = values.Position5;
        strat.Description = values.Description;
        strat.Link = values.Link;
        strat.Status = values.Status;
        strat.UpdatedAt = DateTime.UtcNow;
        strat.Version++;
        await _context.SaveChangesAsync();
        return StratWriteOutcome.Done;
    }

    public async Task<StratWriteOutcome> DeleteAsync(int teamId, int stratId)
    {
        await LockTeamAsync(teamId);
        // Its notes cascade.
        var deleted = await _context.Strats.Where(s => s.Id == stratId && s.TeamId == teamId).ExecuteDeleteAsync();
        return deleted == 1 ? StratWriteOutcome.Done : StratWriteOutcome.NotFound;
    }

    public async Task<StratWriteOutcome> SavePositionsAsync(int teamId, IReadOnlyList<StratSidePositions> sides)
    {
        await LockTeamAsync(teamId);
        var ids = sides.SelectMany(s => s.PlayerIds ?? []).OfType<string>().Distinct().ToList();
        if (await _context.TeamMembers.CountAsync(m => m.TeamId == teamId && ids.Contains(m.UserId)) != ids.Count)
            return StratWriteOutcome.UnknownPlayer;

        foreach (var (side, names, playerIds) in sides)
        {
            if (playerIds != null)
            {
                await _context.StratAssignments.Where(a => a.TeamId == teamId && a.Side == side).ExecuteDeleteAsync();
                for (var i = 0; i < playerIds.Count; i++)
                {
                    if (playerIds[i] is { } playerId)
                        _context.StratAssignments.Add(new StratAssignment { TeamId = teamId, Side = side, Slot = i + 1, UserId = playerId });
                }
            }

            await _context.StratPositions.Where(p => p.TeamId == teamId && p.Side == side).ExecuteDeleteAsync();
            var defaults = StratPositions.DefaultNames(side);
            for (var i = 0; i < names.Count; i++)
            {
                // The default name needs no row, so a team that never renamed anything gets later default changes.
                if (names[i] != defaults[i])
                    _context.StratPositions.Add(new StratPosition { TeamId = teamId, Side = side, Slot = i + 1, Name = names[i] });
            }
        }
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (!ex.IsConnectionFailure())
        {
            // A player left the team after the check above, so the database refused their assignment.
            _context.ChangeTracker.Clear();
            return StratWriteOutcome.UnknownPlayer;
        }
        return StratWriteOutcome.Done;
    }

    public async Task<StratWriteOutcome> AddRoundTypeAsync(int teamId, string name)
    {
        await LockTeamAsync(teamId);
        var existing = await _context.StratRoundTypes.Where(t => t.TeamId == teamId).Select(t => t.Name).ToListAsync();
        if (StratRoundTypes.FindPreset(name) != null || existing.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
            return StratWriteOutcome.NameTaken;
        if (existing.Count >= StratLimits.MaxCustomRoundTypes)
            return StratWriteOutcome.Full;
        _context.StratRoundTypes.Add(new StratRoundType { TeamId = teamId, Name = name });
        await _context.SaveChangesAsync();
        return StratWriteOutcome.Done;
    }

    public async Task<StratWriteOutcome> DeleteRoundTypeAsync(int teamId, int roundTypeId)
    {
        await LockTeamAsync(teamId);
        var type = await _context.StratRoundTypes.SingleOrDefaultAsync(t => t.Id == roundTypeId && t.TeamId == teamId);
        if (type == null)
            return StratWriteOutcome.NotFound;
        if (await _context.Strats.AnyAsync(s => s.TeamId == teamId && s.RoundType == type.Name))
            return StratWriteOutcome.InUse;
        _context.StratRoundTypes.Remove(type);
        await _context.SaveChangesAsync();
        return StratWriteOutcome.Done;
    }

    public async Task<StratWriteOutcome> DeleteNoteAsync(int teamId, int stratId, int noteId)
    {
        var deleted = await _context.StratNotes
            .Where(n => n.Id == noteId && n.StratId == stratId && n.Strat.TeamId == teamId)
            .ExecuteDeleteAsync();
        return deleted == 1 ? StratWriteOutcome.Done : StratWriteOutcome.NotFound;
    }

    public Task<(StratWriteOutcome Outcome, StratNoteWithAuthor? Note)> AddNoteAsync(int teamId, int stratId, string userId, string text) =>
        _context.RunWithRetriesAsync(() => AddNoteOnceAsync(teamId, stratId, userId, text));

    private async Task<(StratWriteOutcome Outcome, StratNoteWithAuthor? Note)> AddNoteOnceAsync(int teamId, int stratId, string userId, string text)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            // Writing the writer's member row to its own value holds it until commit, so a removal waits for
            // this note or wins first and the note isn't saved. Same for the strat: a delete can't slip in
            // between the check and the insert, and notes added at once are counted one after another.
            var member = await _context.TeamMembers
                .Where(m => m.TeamId == teamId && m.UserId == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Role, m => m.Role));
            if (member == 0)
                return (StratWriteOutcome.NotMember, null);
            var strat = await _context.Strats
                .Where(s => s.Id == stratId && s.TeamId == teamId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Name, x => x.Name));
            if (strat == 0)
                return (StratWriteOutcome.NotFound, null);
        }
        catch (DbException ex) when (!ex.IsConnectionFailure())
        {
            return (StratWriteOutcome.Conflict, null);
        }

        if (await _context.StratNotes.CountAsync(n => n.StratId == stratId) >= StratLimits.MaxNotesPerStrat)
            return (StratWriteOutcome.Full, null);

        // Read before the commit: a failed read after it would run the whole thing again and save the note twice.
        var authorName = await _context.Users.Where(u => u.Id == userId).Select(u => u.UserName).SingleOrDefaultAsync();
        var note = new StratNote { StratId = stratId, AuthorId = userId, Text = text, CreatedAt = DateTime.UtcNow };
        _context.StratNotes.Add(note);
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        return (StratWriteOutcome.Done, new StratNoteWithAuthor(note, authorName ?? DisplayName.Deleted));
    }

    public async Task<StratWriteOutcome> DeleteOwnNoteAsync(int teamId, int stratId, int noteId, string userId)
    {
        var deleted = await _context.StratNotes
            .Where(n => n.Id == noteId
                && n.StratId == stratId
                && n.AuthorId == userId
                && n.Strat.TeamId == teamId
                && _context.TeamMembers.Any(m => m.TeamId == teamId && m.UserId == userId))
            .ExecuteDeleteAsync();
        return deleted == 1 ? StratWriteOutcome.Done : StratWriteOutcome.NotFound;
    }

    private IQueryable<StratNoteWithAuthor> NotesWithAuthors(IQueryable<StratNote> notes) =>
        from note in notes.AsNoTracking()
        join user in _context.Users on note.AuthorId equals user.Id into users
        from user in users.DefaultIfEmpty()
        select new StratNoteWithAuthor(note, user.UserName ?? DisplayName.Deleted);

    // The premade or custom type with this name, as the team spells it, or null.
    private async Task<string?> FindRoundTypeAsync(int teamId, string name)
    {
        var preset = StratRoundTypes.FindPreset(name);
        if (preset != null)
            return preset;
        var custom = await _context.StratRoundTypes.Where(t => t.TeamId == teamId).Select(t => t.Name).ToListAsync();
        return custom.FirstOrDefault(n => string.Equals(n, name.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    // The same lock OpponentRepository takes: holds the team row until the manager write commits.
    private Task<int> LockTeamAsync(int teamId) =>
        _context.Teams.Where(t => t.Id == teamId).ExecuteUpdateAsync(s => s.SetProperty(t => t.Name, t => t.Name));
}
