using Microsoft.EntityFrameworkCore;
using RosterSensei.Domain.Entities;
using RosterSensei.Infrastructure.Persistence;

namespace RosterSensei.Infrastructure.Repositories;

// Finds the opponent a match's name belongs to, or makes a new one, and gives the match that opponent's
// spelling. Everything that saves matches goes through here: the form, demo imports and linked calendars.
// The changes are saved with the match. Use one instance per save, so new opponents are made once.
internal sealed class OpponentLinker
{
    private readonly AppDbContext _context;
    private readonly int? _teamId;
    private readonly Dictionary<string, Opponent> _found = new();
    private bool _locked;

    public OpponentLinker(AppDbContext context, int? teamId)
    {
        _context = context;
        _teamId = teamId;
    }

    public async Task LinkAsync(Match match)
    {
        match.OpponentName = match.OpponentName.Trim();
        var key = OpponentName.KeyOf(match.OpponentName);
        if (_teamId is not { } teamId || OpponentName.IsPlaceholder(key))
        {
            match.Opponent = null;
            match.OpponentId = null;
            return;
        }

        var opponent = await FindAsync(key);
        if (opponent == null && !_locked)
        {
            // Writing the team's row (to its own value) takes its lock until commit, so of two saves against
            // the same new opponent the second waits here and then finds the first one's.
            await _context.Teams.Where(t => t.Id == teamId).ExecuteUpdateAsync(s => s.SetProperty(t => t.Name, t => t.Name));
            _locked = true;
            opponent = await FindAsync(key);
        }
        if (opponent == null)
        {
            opponent = new Opponent
            {
                TeamId = teamId,
                Name = match.OpponentName,
                Names = { new OpponentName { TeamId = teamId, Name = match.OpponentName, Key = key } }
            };
            _context.Opponents.Add(opponent);
            _found[key] = opponent;
        }

        match.Opponent = opponent;
        match.OpponentName = opponent.Name;
    }

    // True when the match is against the opponent this name belongs to, whatever spelling it shows.
    public async Task<bool> IsAsync(Match match, string name)
    {
        var key = OpponentName.KeyOf(name);
        return match.OpponentId != null && !OpponentName.IsPlaceholder(key) && (await FindAsync(key))?.Id == match.OpponentId;
    }

    private async Task<Opponent?> FindAsync(string key)
    {
        if (_found.TryGetValue(key, out var known))
            return known;
        var opponent = await _context.OpponentNames
            .Where(n => n.TeamId == _teamId && n.Key == key)
            .Select(n => n.Opponent)
            .FirstOrDefaultAsync();
        if (opponent != null)
            _found[key] = opponent;
        return opponent;
    }
}
