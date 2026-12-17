using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

// Signing in through Steam, which is the only way to sign in.
public interface ISteamSignInService
{
    // Step 1: returns the Steam page to send the browser to. browserKey is the secret the caller keeps in a
    // cookie, so only this browser can finish the sign-in.
    Task<Result<SteamSignInStartedDto>> StartAsync(StartSteamSignInDto dto, string browserKey);

    // Step 2: checks Steam's reply and returns the user ID of the account for that Steam account, making the
    // account on the first sign-in.
    Task<Result<string>> CompleteAsync(CompleteSteamSignInDto dto, string? browserKey, CancellationToken cancellationToken = default);
}
