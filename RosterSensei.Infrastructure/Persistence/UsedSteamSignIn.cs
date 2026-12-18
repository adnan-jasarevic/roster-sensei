namespace RosterSensei.Infrastructure.Persistence;

// A Steam sign-in that was finished, kept until it expires so the same reply can't be used again.
// Only written after Steam has confirmed the reply, so made-up requests can't fill the table.
public class UsedSteamSignIn
{
    public string Id { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
}
