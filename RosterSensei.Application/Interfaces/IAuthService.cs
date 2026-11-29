using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

public record AuthError(string Code, string Description);

// A signed-in session: the access token goes in the response body, the refresh token in an HttpOnly cookie.
public record AuthSession(AuthResponseDto Response, string RefreshToken, DateTime RefreshTokenExpiresAt);

public enum LoginStatus
{
    Success,
    InvalidCredentials,
    // Too many wrong passwords in a row; RetryAfter says for how long.
    LockedOut
}

public record LoginResult(LoginStatus Status, AuthSession? Session = null, TimeSpan? RetryAfter = null);

public interface IAuthService
{
    Task<IReadOnlyList<AuthError>> RegisterAsync(RegisterDto dto);

    Task<LoginResult> LoginAsync(LoginDto dto);

    // Swaps a refresh token for a new access token and a new refresh token. Null when the refresh token is
    // unknown, expired, revoked or reused (a reuse also revokes every token of that login).
    Task<AuthSession?> RefreshAsync(string refreshToken);

    // Revokes the refresh token and every other token of its login. Unknown tokens are ignored.
    Task LogoutAsync(string refreshToken);
}
