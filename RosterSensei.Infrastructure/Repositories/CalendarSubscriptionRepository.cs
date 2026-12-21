using Microsoft.EntityFrameworkCore;
using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;
using RosterSensei.Infrastructure.Persistence;

namespace RosterSensei.Infrastructure.Repositories;

public class CalendarSubscriptionRepository : ICalendarSubscriptionRepository
{
    private readonly AppDbContext _context;

    public CalendarSubscriptionRepository(AppDbContext context)
    {
        _context = context;
    }

    public Task<CalendarSubscription?> GetAsync(string userId, CancellationToken cancellationToken = default) =>
        _context.CalendarSubscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, cancellationToken);

    public async Task<bool> SaveAsync(string userId, string tokenHash, string protectedToken, DateTime now)
    {
        if (!await _context.Users.AnyAsync(u => u.Id == userId && u.DeletedAt == null))
            return false;

        var updated = await _context.CalendarSubscriptions
            .Where(s => s.UserId == userId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.TokenHash, tokenHash)
                .SetProperty(x => x.ProtectedToken, protectedToken)
                .SetProperty(x => x.CreatedAt, now));
        if (updated > 0)
            return true;

        _context.CalendarSubscriptions.Add(new CalendarSubscription
        {
            UserId = userId,
            TokenHash = tokenHash,
            ProtectedToken = protectedToken,
            CreatedAt = now
        });
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Two resets at the same moment, or the account deleted in between: the other request's link stands.
            _context.ChangeTracker.Clear();
            return await _context.Users.AnyAsync(u => u.Id == userId && u.DeletedAt == null);
        }
        return true;
    }

    public Task DeleteAsync(string userId) =>
        _context.CalendarSubscriptions.Where(s => s.UserId == userId).ExecuteDeleteAsync();

    public Task<string?> FindUserIdAsync(string tokenHash, CancellationToken cancellationToken = default) =>
        _context.CalendarSubscriptions.AsNoTracking()
            .Where(s => s.TokenHash == tokenHash
                && _context.Users.Any(u => u.Id == s.UserId && u.DeletedAt == null))
            .Select(s => s.UserId)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<SubscriptionCalendarData> GetCalendarAsync(string userId, DateTime from, DateTime to, CancellationToken cancellationToken = default)
    {
        var teams = await _context.TeamMembers.AsNoTracking()
            .Where(m => m.UserId == userId)
            .OrderBy(m => m.Team.Name)
            .Select(m => new SubscriptionTeam(
                m.TeamId,
                m.Team.Name,
                _context.TeamEventTypes.Any(t => t.TeamId == m.TeamId && t.Preset == EventTypePreset.RecordedMatch)))
            .ToListAsync(cancellationToken);
        var teamIds = teams.Select(t => t.Id).ToList();
        if (teamIds.Count == 0)
            return new SubscriptionCalendarData([], [], [], []);

        var events = await _context.TeamEvents.AsNoTracking()
            .Where(e => teamIds.Contains(e.TeamId) && e.StartTime < to && e.EndTime > from)
            .OrderBy(e => e.StartTime).ThenBy(e => e.Id)
            .Select(e => new SubscriptionEvent(
                e.Id, e.TeamId, e.Title, e.Description, e.StartTime, e.EndTime,
                e.EventType.Name, e.EventType.Preset, e.Version))
            .ToListAsync(cancellationToken);

        var matches = await _context.Matches.AsNoTracking()
            .Where(m => m.TeamId != null && teamIds.Contains(m.TeamId.Value)
                && m.Status != MatchStatus.Cancelled
                && m.ScheduledDate >= from && m.ScheduledDate < to)
            .OrderBy(m => m.ScheduledDate).ThenBy(m => m.Id)
            .Select(m => new
            {
                m.Id, TeamId = m.TeamId!.Value, m.OpponentName, m.Tournament, m.ScheduledDate, m.Type,
                m.Status, m.OurScore, m.OpponentScore, m.Version
            })
            .ToListAsync(cancellationToken);

        var offDays = await _context.TeamOffDays.AsNoTracking()
            .Where(d => teamIds.Contains(d.TeamId) && d.StartTime < to && d.EndTime > from)
            .Select(d => new SubscriptionOffDay(d.TeamId, d.StartTime, d.EndTime))
            .ToListAsync(cancellationToken);

        return new SubscriptionCalendarData(
            teams,
            events,
            matches.Select(m => new SubscriptionMatch(
                m.Id, m.TeamId, m.OpponentName, m.Tournament, m.ScheduledDate, m.Type,
                m.Status == MatchStatus.Finished ? $"{m.OurScore} - {m.OpponentScore}" : null,
                m.Version)).ToList(),
            offDays);
    }
}
