namespace RosterSensei.Application.DTOs;

// A new invite link. Token is only ever returned here; the frontend turns it into the link to share.
public class CreatedInviteDto
{
    public int InviteId { get; set; }
    public string Token { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}

// A team's unused invite link, as its managers see it. The link itself can't be shown again.
public class TeamPendingInviteDto
{
    public int InviteId { get; set; }
    public string SenderUsername { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}

// What someone opening an invite link sees before joining.
public class InvitePreviewDto
{
    public int TeamId { get; set; }
    public string TeamName { get; set; } = string.Empty;
    public string SenderUsername { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public bool AlreadyMember { get; set; }
}

public class JoinedTeamDto
{
    public int TeamId { get; set; }
    public string TeamName { get; set; } = string.Empty;
}
