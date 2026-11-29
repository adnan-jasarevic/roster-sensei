using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

public record AuthError(string Code, string Description);

public enum LoginStatus
{
    Success,
    WrongCredentials,
    // Too many wrong passwords in a row; the account can't log in until the lockout ends.
    LockedOut
}

// Response is set only when Status is Success.
public record LoginResult(LoginStatus Status, AuthResponseDto? Response = null);

public interface IAuthService
{
    Task<IReadOnlyList<AuthError>> RegisterAsync(RegisterDto dto);

    Task<LoginResult> LoginAsync(LoginDto dto);
}
