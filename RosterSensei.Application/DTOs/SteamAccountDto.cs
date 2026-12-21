namespace RosterSensei.Application.DTOs;

// The signed-in user's own account.
public class AccountDto
{
    // The name teammates see. Starts as the Steam name (or the name picked at sign-up) and can be changed.
    public string DisplayName { get; set; } = string.Empty;

    // The email given at sign-up, or null. Only used to sign in.
    public string? Email { get; set; }

    // True when the account can sign in with a password.
    public bool HasPassword { get; set; }

    public SteamAccountDto Steam { get; set; } = new();
}

public class SteamAccountDto
{
    // Null when no Steam account is linked: accounts that sign in with a password, and old accounts.
    public string? SteamId { get; set; }
    public string? ProfileUrl { get; set; }

    // True when the Steam account was proven by signing in through Steam.
    public bool Verified { get; set; }

    // Stored public Steam name and avatar, refreshed weekly. Null until Steam has answered once.
    public string? PersonaName { get; set; }
    public string? AvatarUrl { get; set; }
}

public class ChangeDisplayNameDto
{
    public string DisplayName { get; set; } = string.Empty;
}
