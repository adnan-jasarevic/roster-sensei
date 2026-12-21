using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using RosterSensei.Infrastructure.Persistence;
using RosterSensei.Infrastructure.Services;

namespace RosterSensei.Infrastructure.Repositories;

public record IssuedRefreshToken(string Token, string UserId, DateTime ExpiresAt);

public enum RefreshStatus
{
    Rotated,
    // Unknown, expired or revoked.
    Invalid,
    // A token that was already replaced came back after the grace period: the family is revoked.
    Reused
}

public record RefreshOutcome(RefreshStatus Status, IssuedRefreshToken? Token = null, string? UserId = null);

// Rotating refresh tokens, stored hashed. Each refresh replaces the token; presenting a replaced one again
// means it was copied, so every token of that login (the family) is revoked.
public sealed class RefreshTokenStore
{
    private readonly AppDbContext _context;
    private readonly AuthTokenSettings _settings;
    private readonly TimeProvider _time;

    public RefreshTokenStore(AppDbContext context, AuthTokenSettings settings, TimeProvider time)
    {
        _context = context;
        _settings = settings;
        _time = time;
    }

    // A new login: a new family.
    public Task<IssuedRefreshToken> IssueAsync(string userId) => AddAsync(userId, Guid.NewGuid());

    public async Task<RefreshOutcome> RotateAsync(string token)
    {
        var hash = Hash(token);
        var current = await FindAsync(hash);
        if (current == null)
            return new RefreshOutcome(RefreshStatus.Invalid);

        var now = Now();
        if (current.RevokedAt != null || current.ExpiresAt <= now)
            return new RefreshOutcome(RefreshStatus.Invalid);

        if (current.ReplacedAt == null)
        {
            // The update decides who gets it: when two refreshes race, only one marks the token replaced.
            var claimed = await _context.RefreshTokens
                .Where(t => t.Id == current.Id && t.ReplacedAt == null && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.ReplacedAt, now));
            if (claimed == 1)
                return new RefreshOutcome(RefreshStatus.Rotated, await AddAsync(current.UserId, current.FamilyId), current.UserId);

            current = await FindAsync(hash);
            if (current == null || current.RevokedAt != null)
                return new RefreshOutcome(RefreshStatus.Invalid);
        }

        // Replaced a moment ago: most likely the same browser twice, so it gets a token of the same family.
        if (now - current.ReplacedAt!.Value <= _settings.ReuseGrace)
            return new RefreshOutcome(RefreshStatus.Rotated, await AddAsync(current.UserId, current.FamilyId), current.UserId);

        await RevokeFamilyAsync(current.FamilyId);
        return new RefreshOutcome(RefreshStatus.Reused, UserId: current.UserId);
    }

    // Logout: the token and every other token of its login stop working.
    public async Task RevokeAsync(string token)
    {
        var current = await FindAsync(Hash(token));
        if (current != null)
            await RevokeFamilyAsync(current.FamilyId);
    }

    // Signing out everywhere: every token of every login of the user stops working.
    public Task RevokeAllAsync(string userId)
    {
        var now = Now();
        return _context.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now));
    }

    // Replaced and revoked tokens are kept until they expire, so a copy that turns up later is still recognised.
    public async Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = Now();
        return await _context.RefreshTokens.Where(t => t.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
    }

    private async Task<IssuedRefreshToken> AddAsync(string userId, Guid familyId)
    {
        var now = Now();
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var expiresAt = now + _settings.RefreshTokenLifetime;
        _context.RefreshTokens.Add(new RefreshToken
        {
            UserId = userId,
            FamilyId = familyId,
            TokenHash = Hash(token),
            CreatedAt = now,
            ExpiresAt = expiresAt
        });
        await _context.SaveChangesAsync();
        return new IssuedRefreshToken(token, userId, expiresAt);
    }

    private Task RevokeFamilyAsync(Guid familyId)
    {
        var now = Now();
        return _context.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now));
    }

    private Task<RefreshToken?> FindAsync(string hash) =>
        _context.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash);

    private DateTime Now() => _time.GetUtcNow().UtcDateTime;

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
