using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using RosterSensei.Application.Interfaces;
using RosterSensei.Infrastructure.Persistence;

namespace RosterSensei.Infrastructure.Services;

// Remembers for a minute that an account exists, so the check costs one small query per user per minute
// instead of one per request. Deleting an account on this instance forgets it at once; with several API
// instances the others notice within the minute.
public sealed class ActiveUsers : IActiveUsers, IDisposable
{
    private static readonly TimeSpan RememberFor = TimeSpan.FromMinutes(1);

    // Bounded, so a flood of different tokens can't grow it without limit.
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 10_000 });
    private readonly IServiceScopeFactory _scopes;

    public ActiveUsers(IServiceScopeFactory scopes)
    {
        _scopes = scopes;
    }

    public async Task<bool> IsActiveAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (_cache.TryGetValue(userId, out _))
            return true;

        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var active = await db.Users.AnyAsync(u => u.Id == userId && u.DeletedAt == null, cancellationToken);

        // Only "exists" is remembered: a deleted account never comes back, so there is nothing to save.
        if (active)
            _cache.Set(userId, true, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = RememberFor, Size = 1 });
        return active;
    }

    public void Forget(string userId) => _cache.Remove(userId);

    public void Dispose() => _cache.Dispose();
}
