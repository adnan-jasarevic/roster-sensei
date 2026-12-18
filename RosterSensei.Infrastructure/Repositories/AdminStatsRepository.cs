using Microsoft.EntityFrameworkCore;
using RosterSensei.Application.Interfaces;
using RosterSensei.Infrastructure.Persistence;

namespace RosterSensei.Infrastructure.Repositories;

public class AdminStatsRepository : IAdminStatsRepository
{
    private readonly AppDbContext _context;

    public AdminStatsRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<(int Total, int WithoutDate)> CountAccountsAsync(CancellationToken cancellationToken = default)
    {
        var accounts = _context.Users.Where(u => u.DeletedAt == null);
        return (await accounts.CountAsync(cancellationToken),
            await accounts.CountAsync(u => u.CreatedAt == null, cancellationToken));
    }

    public Task<List<DateTime>> GetSignUpsAsync(DateTime since, CancellationToken cancellationToken = default) =>
        _context.Users
            .Where(u => u.CreatedAt != null && u.CreatedAt >= since)
            .Select(u => u.CreatedAt!.Value)
            .ToListAsync(cancellationToken);

    public Task<int> CountTeamsAsync(CancellationToken cancellationToken = default) =>
        _context.Teams.CountAsync(cancellationToken);

    public Task<int> CountActiveTeamsAsync(DateTime since, CancellationToken cancellationToken = default) =>
        _context.Teams.CountAsync(t =>
            _context.TeamEvents.Any(e => e.TeamId == t.Id && e.FeedId == null && e.CreatedAt >= since)
            || _context.Matches.Any(m => m.TeamId == t.Id && m.CreatedAt >= since)
            || _context.MatchDemoImports.Any(d => d.TeamId == t.Id && d.ImportedAt >= since)
            || _context.TeamMembers.Any(m => m.TeamId == t.Id
                && _context.UserAvailabilities.Any(a => a.UserId == m.UserId && a.UpdatedAt >= since)),
            cancellationToken);

    public Task<int> CountDemosAsync(DateTime? since = null, CancellationToken cancellationToken = default) =>
        _context.MatchDemoImports.CountAsync(d => since == null || d.ImportedAt >= since, cancellationToken);
}
