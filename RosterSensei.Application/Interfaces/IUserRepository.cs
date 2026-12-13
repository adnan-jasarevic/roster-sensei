namespace RosterSensei.Application.Interfaces;

// The user's Steam account. SteamId is null only for old accounts made before sign-in went Steam-only.
// PersonaName and AvatarUrl are the stored public Steam name and avatar, null until Steam has answered once.
public sealed record SteamLink(string? SteamId, bool Verified, string? PersonaName, string? AvatarUrl);

public sealed record AccountDetails(string DisplayName, SteamLink Steam);

public interface IUserRepository
{
    // Null when the user doesn't exist.
    Task<AccountDetails?> GetAccountAsync(string userId, CancellationToken cancellationToken = default);

    // Rejected when the user doesn't exist, Conflict when another user already has this name.
    Task<WriteOutcome> SetDisplayNameAsync(string userId, string displayName);

    // Stores the Steam name and avatar (when profile isn't null) and when to look them up next. Only writes
    // while the user still has steamId, so a lookup that finishes late can't put the wrong account's name back.
    Task SaveSteamProfileAsync(string userId, string steamId, SteamProfile? profile, DateTime nextRefreshAt);
}
