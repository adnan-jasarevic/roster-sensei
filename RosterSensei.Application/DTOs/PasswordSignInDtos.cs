namespace RosterSensei.Application.DTOs;

// Signing up and in with a password, for players who don't want to sign in through Steam.

public class RegisterDto
{
    // Becomes the display name, and can be used to sign in.
    public string Username { get; set; } = string.Empty;

    // Optional. Can be used to sign in instead of the name. Nothing is ever sent to it.
    public string? Email { get; set; }

    public string Password { get; set; } = string.Empty;
}

public class LoginDto
{
    // The display name or the email.
    public string Login { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

public class ChangePasswordDto
{
    public string CurrentPassword { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}
