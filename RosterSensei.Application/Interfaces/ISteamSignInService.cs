using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

// Signing in through Steam, and linking Steam to an account that signs in with a password.
public interface ISteamSignInService
{
    // Step 1: returns the Steam page to send the browser to. browserKey is the secret the caller keeps in a
    // cookie, so only this browser can finish the sign-in. linkingUserId is the signed-in user when they're
    // linking Steam to their account instead of signing in.
    Result<SteamSignInStartedDto> Start(StartSteamSignInDto dto, string browserKey, string? linkingUserId = null);

    // Step 2: checks Steam's reply and returns the user ID of the account for that Steam account, making the
    // account on the first sign-in.
    Task<Result<string>> CompleteAsync(CompleteSteamSignInDto dto, string? browserKey, CancellationToken cancellationToken = default);

    // Step 2 of linking: checks Steam's reply to a link that userId started and returns the Steam ID it proved.
    Task<Result<string>> CompleteLinkAsync(string userId, CompleteSteamSignInDto dto, string? browserKey, CancellationToken cancellationToken = default);
}
