namespace RosterSensei.Domain.Entities;

// The last time a manager reminded a team's players to fill in one week's availability. One row per team
// and week, so the reminder can be limited to once every few hours.
public class AvailabilityNudge
{
    public int TeamId { get; set; }
    public Team Team { get; set; } = null!;

    // The Monday the week starts on.
    public DateOnly WeekStart { get; set; }

    public DateTime LastSentAt { get; set; }
    public string SentByUserId { get; set; } = string.Empty;
}
