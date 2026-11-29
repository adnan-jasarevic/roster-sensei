namespace RosterSensei.Application.DTOs;

public class TeamInviteDto
{
    public int InviteId { get; set; }
    public int TeamId { get; set; }
    public string TeamName { get; set; } = string.Empty;
    public string SenderUsername { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}

// A team's pending invite, as its managers see it.
public class TeamPendingInviteDto
{
    public int InviteId { get; set; }
    public string Email { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string SenderUsername { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}
