using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

// A signed-in session: the access token goes in the response body, the refresh token in an HttpOnly cookie.
public record AuthSession(AuthResponseDto Response, string RefreshToken, DateTime RefreshTokenExpiresAt);

public enum LoginStatus
{
    Success,
    WrongCredentials,
    // Too many wrong passwords in a row; RetryAfter says for how long.
    LockedOut
}

public record LoginResult(LoginStatus Status, AuthSession? Session = null, TimeSpan? RetryAfter = null);

public interface IAuthService
{
    // Starts a session for a user who just signed in through Steam. Null when the user doesn't exist.
    Task<AuthSession?> StartSessionAsync(string userId);

    // Makes an account that signs in with a password, and signs it in. Fails when the name or email is taken
    // or the password isn't accepted.
    Task<Result<AuthSession>> RegisterAsync(RegisterDto dto);

    // Signs in with the display name or email and the password. Wrong passwords are counted, and enough of
    // them in a row lock the account for a while (Lockout:MaxFailedAttempts, Lockout:Minutes).
    Task<LoginResult> LoginAsync(LoginDto dto);

    // Changes the password of an account that has one. A wrong current password counts like a wrong login.
    // On success every session of the user ends, and a new one starts for the device that asked.
    Task<LoginResult> ChangePasswordAsync(string userId, ChangePasswordDto dto);

    // Swaps a refresh token for a new access token and a new refresh token. Null when the refresh token is
    // unknown, expired, revoked or reused (a reuse also revokes every token of that login).
    Task<AuthSession?> RefreshAsync(string refreshToken);

    // Revokes the refresh token and every other token of its login. Unknown tokens are ignored.
    Task LogoutAsync(string refreshToken);

    // Revokes every refresh token of the user, on every device. Access tokens already handed out still work
    // until they expire (at most the access token lifetime, 15 minutes).
    Task LogoutEverywhereAsync(string userId);
}
