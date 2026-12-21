using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using RosterSensei.Application.Interfaces;
using RosterSensei.Infrastructure.Persistence;

namespace RosterSensei.Infrastructure.Repositories;

// States are encrypted and signed with the app's Data Protection keys, which live in the database, so a
// sign-in survives an API restart and can finish on any API instance.
public sealed class SteamSignInStateStore : ISteamSignInStateStore
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private readonly AppDbContext _context;
    private readonly IDataProtectionProvider _protection;
    private readonly TimeProvider _time;

    public SteamSignInStateStore(AppDbContext context, IDataProtectionProvider protection, TimeProvider time)
    {
        _context = context;
        _protection = protection;
        _time = time;
    }

    public string Issue(string browserKey, string returnPage, string? linkingUserId = null)
    {
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var expires = (Now() + Lifetime).Ticks.ToString(CultureInfo.InvariantCulture);
        return Protector(browserKey, returnPage, linkingUserId).Protect($"{id}.{expires}");
    }

    public SteamSignInTicket? Read(string state, string browserKey, string returnPage, string? linkingUserId = null)
    {
        string content;
        try
        {
            content = Protector(browserKey, returnPage, linkingUserId).Unprotect(state);
        }
        catch (CryptographicException)
        {
            return null;
        }

        var parts = content.Split('.');
        var expiresAt = new DateTime(long.Parse(parts[1], CultureInfo.InvariantCulture), DateTimeKind.Utc);
        return expiresAt > Now() ? new SteamSignInTicket(parts[0], expiresAt) : null;
    }

    public async Task<bool> TryUseAsync(SteamSignInTicket ticket)
    {
        // It may have expired while Steam was answering, and then an earlier use may be forgotten already.
        if (ticket.ExpiresAt <= Now())
            return false;

        var used = new UsedSteamSignIn { Id = ticket.Id, ExpiresAt = ticket.ExpiresAt };
        _context.UsedSteamSignIns.Add(used);
        try
        {
            await _context.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException ex) when (!ex.IsConnectionFailure())
        {
            // The primary key decides who gets it: someone else already used this sign-in.
            _context.Entry(used).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = Now();
        return await _context.UsedSteamSignIns.Where(s => s.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
    }

    // The browser key and the page are part of the encryption purpose, so a state only opens with both. A
    // state for linking also has the user in it, so it never opens as one for signing in, or for someone else.
    private IDataProtector Protector(string browserKey, string returnPage, string? linkingUserId)
    {
        var protector = _protection.CreateProtector("RosterSensei.SteamSignIn.v1", Hash(browserKey), Hash(returnPage));
        return linkingUserId == null ? protector : protector.CreateProtector("Link", Hash(linkingUserId));
    }

    private DateTime Now() => _time.GetUtcNow().UtcDateTime;

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
