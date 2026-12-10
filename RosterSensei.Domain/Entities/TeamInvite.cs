using RosterSensei.Domain.Enums;

namespace RosterSensei.Domain.Entities;

// An invite link. A manager creates it and sends it to a player however they like (Discord, Steam chat...).
// The first signed-in user who opens it can join the team as a Player, once, while it hasn't expired.
public class TeamInvite
{
    // A pending invite can be used for this long after it was created.
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(72);

    public int Id { get; set; }
    public int TeamId { get; set; }
    public Team Team { get; set; } = null!;

    // SHA-256 of the token in the link. The token itself is only shown once, when the link is created, so a
    // copy of the database can't be used to join a team. Null for invites from before invite links.
    public string? TokenHash { get; set; }

    // Who joined the team with this link. Null until it's used.
    public string? AcceptedByUserId { get; set; }

    public string SenderUserId { get; set; } = string.Empty;

    public InviteStatus Status { get; set; } = InviteStatus.Pending;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RespondedAt { get; set; }

    public DateTime ExpiresAt => CreatedAt + Lifetime;

    // Invites created at or before this moment have expired.
    public static DateTime ExpiryCutoff(DateTime utcNow) => utcNow - Lifetime;
}
