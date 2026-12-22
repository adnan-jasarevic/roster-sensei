using Microsoft.EntityFrameworkCore;
using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;
using RosterSensei.Infrastructure.Persistence;

namespace RosterSensei.Infrastructure.Repositories;

public class OpponentRepository : IOpponentRepository
{
    private readonly AppDbContext _context;

    public OpponentRepository(AppDbContext context)
    {
        _context = context;
    }

    public Task<List<Opponent>> GetByTeamAsync(int teamId, CancellationToken cancellationToken = default) =>
        _context.Opponents
            .AsNoTracking()
            .Include(o => o.Names)
            .Include(o => o.Matches).ThenInclude(m => m.Maps)
            .AsSplitQuery()
            .Where(o => o.TeamId == teamId)
            .ToListAsync(cancellationToken);

    public async Task<OpponentWriteOutcome> UpdateAsync(int teamId, int opponentId, string name, string? notes, int expectedVersion)
    {
        await LockTeamAsync(teamId);
        var opponent = await FindAsync(teamId, opponentId);
        if (opponent == null)
            return OpponentWriteOutcome.NotFound;
        if (opponent.Version != expectedVersion)
            return OpponentWriteOutcome.Conflict;

        if (opponent.Name != name)
        {
            var key = OpponentName.KeyOf(name);
            var known = await _context.OpponentNames.SingleOrDefaultAsync(n => n.TeamId == teamId && n.Key == key);
            if (known != null && known.OpponentId != opponentId)
            {
                // One left over from a corrected typo isn't shown anywhere, so it can't be in the way either.
                if (!await _context.Opponents.AnyAsync(o => o.Id == known.OpponentId && o.Notes == null && !o.Matches.Any()))
                    return OpponentWriteOutcome.NameTaken;
                await _context.Opponents.Where(o => o.Id == known.OpponentId).ExecuteDeleteAsync();
                _context.ChangeTracker.Clear();
                opponent = (await FindAsync(teamId, opponentId))!;
                known = null;
            }
            if (known == null)
                _context.OpponentNames.Add(new OpponentName { OpponentId = opponentId, TeamId = teamId, Name = name, Key = key });
            else
                known.Name = name;
            opponent.Name = name;
            await RenameMatchesAsync(opponentId, opponentId, name);
        }

        opponent.Notes = notes;
        opponent.Version++;
        await _context.SaveChangesAsync();
        return OpponentWriteOutcome.Done;
    }

    public async Task<OpponentWriteOutcome> MergeAsync(int teamId, int opponentId, int intoOpponentId)
    {
        await LockTeamAsync(teamId);
        var from = await FindAsync(teamId, opponentId);
        var into = await FindAsync(teamId, intoOpponentId);
        if (from == null || into == null)
            return OpponentWriteOutcome.NotFound;

        var notes = string.Join("\n\n", new[] { into.Notes, from.Notes }.Where(n => !string.IsNullOrWhiteSpace(n)));
        if (notes.Length > OpponentLimits.MaxNotesLength)
            return OpponentWriteOutcome.NotesTooLong;

        into.Notes = notes.Length == 0 ? null : notes;
        into.Version++;
        await _context.SaveChangesAsync();

        await _context.OpponentNames
            .Where(n => n.OpponentId == opponentId)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.OpponentId, intoOpponentId));
        await RenameMatchesAsync(opponentId, intoOpponentId, into.Name);
        await _context.Opponents.Where(o => o.Id == opponentId).ExecuteDeleteAsync();
        return OpponentWriteOutcome.Done;
    }

    public async Task<OpponentWriteOutcome> RemoveNameAsync(int teamId, int opponentId, int nameId)
    {
        await LockTeamAsync(teamId);
        var opponent = await FindAsync(teamId, opponentId);
        var name = await _context.OpponentNames.SingleOrDefaultAsync(n => n.Id == nameId && n.OpponentId == opponentId && n.TeamId == teamId);
        // Its own name always stays.
        if (opponent == null || name == null || name.Key == OpponentName.KeyOf(opponent.Name))
            return OpponentWriteOutcome.NotFound;
        _context.OpponentNames.Remove(name);
        await _context.SaveChangesAsync();
        return OpponentWriteOutcome.Done;
    }

    // The same lock OpponentLinker takes for a new opponent: changes to a team's opponents run one at a time.
    private Task<int> LockTeamAsync(int teamId) =>
        _context.Teams.Where(t => t.Id == teamId).ExecuteUpdateAsync(s => s.SetProperty(t => t.Name, t => t.Name));

    private Task<Opponent?> FindAsync(int teamId, int opponentId) =>
        _context.Opponents.SingleOrDefaultAsync(o => o.Id == opponentId && o.TeamId == teamId);

    // The version goes up, so an edit opened before this can't put the old name back.
    private Task<int> RenameMatchesAsync(int fromId, int toId, string name) =>
        _context.Matches
            .Where(m => m.OpponentId == fromId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.OpponentId, toId)
                .SetProperty(m => m.OpponentName, name)
                .SetProperty(m => m.Version, m => m.Version + 1));
}
