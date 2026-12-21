namespace RosterSensei.Application.DTOs;

// The signed-in user's private calendar link. The page builds the full address from the token.
public class CalendarSubscriptionDto
{
    // Null when the user has no link (yet, or after turning it off).
    public string? Token { get; set; }
    public DateTime? CreatedAt { get; set; }
}
