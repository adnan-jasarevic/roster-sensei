namespace RosterSensei.Infrastructure.Persistence;

// One refresh token of a signed-in session. TokenHash is a SHA-256 hash of the token in the browser's cookie,
// so the database never holds a token that could be used. Every login starts a new family; each refresh
// replaces the token with a new one in the same family.
public class RefreshToken
{
    public long Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public Guid FamilyId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }

    // Set when a refresh used this token and got a new one. Using it again after that is a reuse.
    public DateTime? ReplacedAt { get; set; }

    // Set on logout or when a reuse was detected, on every token of the family.
    public DateTime? RevokedAt { get; set; }
}
