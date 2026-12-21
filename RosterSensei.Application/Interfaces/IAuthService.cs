using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

// A signed-in session: the access token goes in the response body, the refresh token in an HttpOnly cookie.
public record AuthSession(AuthResponseDto Response, string RefreshToken, DateTime RefreshTokenExpiresAt);

public interface IAuthService
{
    // Starts a session for a user who just signed in through Steam. Null when the user doesn't exist.
    Task<AuthSession?> StartSessionAsync(string userId);

    // Swaps a refresh token for a new access token and a new refresh token. Null when the refresh token is
    // unknown, expired, revoked or reused (a reuse also revokes every token of that login).
    Task<AuthSession?> RefreshAsync(string refreshToken);

    // Revokes the refresh token and every other token of its login. Unknown tokens are ignored.
    Task LogoutAsync(string refreshToken);

    // Revokes every refresh token of the user, on every device. Access tokens already handed out still work
    // until they expire (at most the access token lifetime, 15 minutes).
    Task LogoutEverywhereAsync(string userId);
}
