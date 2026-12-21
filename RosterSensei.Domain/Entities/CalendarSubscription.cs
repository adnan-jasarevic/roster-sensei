namespace RosterSensei.Domain.Entities;

// A player's private calendar link, which calendar apps subscribe to. One per user, covering every team they
// are in right now, so leaving a team takes its events out of the calendar. Goes with the user.
public class CalendarSubscription
{
    public string UserId { get; set; } = string.Empty;

    // SHA-256 of the token in the link, to find the link's owner. Unique.
    public string TokenHash { get; set; } = string.Empty;

    // The token itself, encrypted with the app's Data Protection keys, so the Account page can show the link
    // again. Resetting the link replaces both, and the old link stops working.
    public string ProtectedToken { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
