using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;
using RosterSensei.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace RosterSensei.Infrastructure.Repositories;

public class DemoImportRepository : IDemoImportRepository
{
    private readonly AppDbContext _context;

    public DemoImportRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<(int MatchId, int MapOrder, string OpponentName)?> FindImportAsync(int teamId, string fingerprint)
    {
        var found = await _context.MatchDemoImports
            .AsNoTracking()
            .Where(i => i.TeamId == teamId && i.Fingerprint == fingerprint)
            .Select(i => new { i.MatchId, i.MapOrder, i.Match.OpponentName })
            .FirstOrDefaultAsync();
        return found == null ? null : (found.MatchId, found.MapOrder, found.OpponentName);
    }

}
