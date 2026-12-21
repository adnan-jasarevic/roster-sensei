namespace RosterSensei.Application.Interfaces;

// The user's Steam account. SteamId is null for accounts that sign in with a password and haven't linked
// Steam (and for old accounts from before Steam sign-in). PersonaName and AvatarUrl are the stored public
// Steam name and avatar, null until Steam has answered once.
public sealed record SteamLink(string? SteamId, bool Verified, string? PersonaName, string? AvatarUrl);

// Email is null when none was given; HasPassword is false for accounts that only sign in through Steam.
public sealed record AccountDetails(string DisplayName, string? Email, bool HasPassword, SteamLink Steam);

public interface IUserRepository
{
    // Null when the user doesn't exist.
    Task<AccountDetails?> GetAccountAsync(string userId, CancellationToken cancellationToken = default);

    // Rejected when the user doesn't exist, Conflict when another user already has this name.
    Task<WriteOutcome> SetDisplayNameAsync(string userId, string displayName);

    // Links a Steam account the user proved they own by signing in through Steam. An unverified (pasted)
    // link of the same account on another user is removed, since that user never proved it was theirs.
    // Conflict when another user has it verified; the unique index also catches two links racing.
    // Rejected when the user doesn't exist.
    Task<WriteOutcome> LinkVerifiedSteamIdAsync(string userId, string steamId);

    // Stores the Steam name and avatar (when profile isn't null) and when to look them up next. Only writes
    // while the user still has steamId, so a lookup that finishes late can't put the wrong account's name back.
    Task SaveSteamProfileAsync(string userId, string steamId, SteamProfile? profile, DateTime nextRefreshAt);
}
