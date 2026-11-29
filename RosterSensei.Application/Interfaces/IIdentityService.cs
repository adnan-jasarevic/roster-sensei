namespace RosterSensei.Application.Interfaces;

public interface IIdentityService
{
    Task<(bool Exists, string UserId)> CheckUserExistsAndGetIdAsync(string email);
    Task<string> GetUsernameByIdAsync(string userId);

    // Usernames for many users in one query, keyed by user ID. Unknown IDs are left out.
    Task<Dictionary<string, string>> GetUsernamesByIdsAsync(IEnumerable<string> userIds);

    // The accounts linked to these SteamID64s, keyed by Steam ID. Unlinked ones are left out.
    Task<Dictionary<string, SteamAccountLink>> GetUserIdsBySteamIdsAsync(IEnumerable<string> steamIds);
}

// A user's linked Steam account. Verified is false for an old link that was pasted in before Steam
// sign-in existed, so nobody has proved they own that Steam account.
public sealed record SteamAccountLink(string UserId, bool Verified);
