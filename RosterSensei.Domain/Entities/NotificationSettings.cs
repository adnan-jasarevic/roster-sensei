using RosterSensei.Domain.Enums;

namespace RosterSensei.Domain.Entities;

// Which notifications a user wants in their bell. A user without a row gets everything, so only people
// who turned something off have one. Applies in every team they're in.
public class NotificationSettings
{
    public string UserId { get; set; } = string.Empty;

    public bool AvailabilityReminders { get; set; } = true;
    // A new event or match.
    public bool NewSchedule { get; set; } = true;
    // An event or match moved or cancelled.
    public bool ScheduleChanges { get; set; } = true;
    public bool Results { get; set; } = true;
    // Being put in a match's lineup.
    public bool Lineups { get; set; } = true;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public bool Allows(NotificationCategory category) => category switch
    {
        NotificationCategory.AvailabilityReminders => AvailabilityReminders,
        NotificationCategory.NewSchedule => NewSchedule,
        NotificationCategory.ScheduleChanges => ScheduleChanges,
        NotificationCategory.Results => Results,
        NotificationCategory.Lineups => Lineups,
        _ => true
    };
}
