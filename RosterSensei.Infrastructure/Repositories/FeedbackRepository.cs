using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;
using RosterSensei.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace RosterSensei.Infrastructure.Repositories;

public class FeedbackRepository : IFeedbackRepository
{
    private readonly AppDbContext _context;

    public FeedbackRepository(AppDbContext context)
    {
        _context = context;
    }

    public Task<bool> AddWithinLimitAsync(Feedback feedback, DateTime since, int maxPerDay) =>
        _context.RunWithRetriesAsync(() => AddWithinLimitOnceAsync(feedback, since, maxPerDay));

    private async Task<bool> AddWithinLimitOnceAsync(Feedback feedback, DateTime since, int maxPerDay)
    {
        await using var transaction = await _context.Database.BeginOrJoinTransactionAsync();

        // Locks the user's row (a write that changes nothing) so a second send from the same user waits here
        // until this one commits, and then counts it. A deleted account's row is still there, but can't send.
        var locked = await _context.Users
            .Where(u => u.Id == feedback.UserId && u.DeletedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.UserName, u => u.UserName));
        if (locked == 0)
            return false;

        var sent = await _context.Feedback.CountAsync(f => f.UserId == feedback.UserId && f.CreatedAt > since);
        if (sent >= maxPerDay)
            return false;

        _context.Feedback.Add(feedback);
        await _context.SaveChangesAsync();
        if (transaction != null)
            await transaction.CommitAsync();
        return true;
    }

    public Task<List<FeedbackDto>> GetLatestAsync(int max, CancellationToken cancellationToken = default) =>
        _context.Feedback
            .AsNoTracking()
            .OrderByDescending(f => f.CreatedAt)
            .ThenByDescending(f => f.Id)
            .Take(max)
            .Join(_context.Users, f => f.UserId, u => u.Id, (f, u) => new FeedbackDto
            {
                Id = f.Id,
                Message = f.Message,
                Page = f.Page,
                CreatedAt = f.CreatedAt,
                Username = u.UserName ?? string.Empty,
                SteamName = u.SteamPersonaName,
                SteamId = u.SteamId
            })
            .ToListAsync(cancellationToken);

    public async Task<bool> DeleteAsync(int feedbackId) =>
        await _context.Feedback.Where(f => f.Id == feedbackId).ExecuteDeleteAsync() == 1;
}
