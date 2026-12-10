namespace RosterSensei.Application.DTOs;

// The signed-in user's own account.
public class AccountDto
{
    // The name teammates see. Starts as the Steam name and can be changed.
    public string DisplayName { get; set; } = string.Empty;
    public SteamAccountDto Steam { get; set; } = new();
}

public class SteamAccountDto
{
    // Null only for old accounts made before sign-in went Steam-only.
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
