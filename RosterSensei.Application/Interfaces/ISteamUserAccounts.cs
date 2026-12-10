namespace RosterSensei.Application.Interfaces;

// Accounts are Steam accounts: signing in through Steam finds the account with that Steam ID, or makes one.
public interface ISteamUserAccounts
{
    // The user who signed in through Steam with this Steam ID, or null when there is none yet.
    Task<string?> FindBySteamIdAsync(string steamId);

    // Makes the account for a first Steam sign-in and returns its user ID. The display name starts as the
    // Steam name (with a number added when that's taken). Takes the Steam ID over from an account that only
    // had it pasted in. When another request made the account for this Steam ID at the same moment, returns
    // that account instead.
    Task<string> CreateAsync(string steamId, SteamProfile? profile, DateTime nextProfileRefreshAt);
}
