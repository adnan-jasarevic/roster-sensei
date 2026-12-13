using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RosterSensei.Application.Common;
using RosterSensei.Application.Interfaces;
using RosterSensei.Infrastructure.Persistence;

namespace RosterSensei.Infrastructure.Identity;

public sealed class SteamUserAccounts : ISteamUserAccounts
{
    // Plain name, then "name 2" to "name 9", then a random number. Each try is a real insert, so a name
    // taken by a sign-up at the same moment just moves on to the next one.
    private const int NumberedTries = 8;
    private const int RandomTries = 5;

    private readonly UserManager<AppUser> _userManager;
    private readonly AppDbContext _db;

    public SteamUserAccounts(UserManager<AppUser> userManager, AppDbContext db)
    {
        _userManager = userManager;
        _db = db;
    }

    public async Task<string?> FindBySteamIdAsync(string steamId) =>
        await _db.Users
            .Where(u => u.SteamId == steamId && u.SteamVerified)
            .Select(u => u.Id)
            .FirstOrDefaultAsync();

    public async Task<string> CreateAsync(string steamId, SteamProfile? profile, DateTime nextProfileRefreshAt)
    {
        // An account that only had this Steam ID pasted in never proved it owns it, so the real owner takes
        // it over. Single-column update: it can't overwrite anything else on that account.
        await _db.Users
            .Where(u => u.SteamId == steamId && !u.SteamVerified)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.SteamId, (string?)null)
                .SetProperty(u => u.SteamPersonaName, (string?)null)
                .SetProperty(u => u.SteamAvatarUrl, (string?)null)
                .SetProperty(u => u.SteamProfileRefreshDueAt, (DateTime?)null));

        var baseName = DisplayName.FromSteamName(profile?.PersonaName);
        foreach (var name in CandidateNames(baseName))
        {
            var user = new AppUser
            {
                UserName = name,
                SteamId = steamId,
                SteamVerified = true,
                SteamPersonaName = profile?.PersonaName,
                SteamAvatarUrl = profile?.AvatarUrl,
                SteamProfileRefreshDueAt = nextProfileRefreshAt
            };

            IdentityResult result;
            try
            {
                result = await _userManager.CreateAsync(user);
            }
            catch (DbUpdateException ex) when (!ex.IsConnectionFailure())
            {
                // Lost a race on a unique index: the failed insert stays tracked unless it's detached.
                _db.Entry(user).State = EntityState.Detached;

                // The same person signing in twice at once (two tabs): the other request made the account.
                if (await FindBySteamIdAsync(steamId) is { } existing)
                    return existing;
                continue;
            }

            if (result.Succeeded)
                return user.Id;
            if (!result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.DuplicateUserName)))
                throw new InvalidOperationException("Couldn't create the account: " + string.Join(" ", result.Errors.Select(e => e.Description)));
        }

        throw new InvalidOperationException("Couldn't find a free display name for a new account.");
    }

    private static IEnumerable<string> CandidateNames(string baseName)
    {
        yield return baseName;
        for (var number = 2; number < 2 + NumberedTries; number++)
            yield return DisplayName.WithSuffix(baseName, number);
        for (var i = 0; i < RandomTries; i++)
            yield return DisplayName.WithSuffix(baseName, RandomNumberGenerator.GetInt32(10_000, 100_000));
    }
}
