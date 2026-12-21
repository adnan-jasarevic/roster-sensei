namespace RosterSensei.Application.DTOs;

public class NotificationDto
{
    public int Id { get; set; }

    // A NotificationType name, like "AvailabilityReminder" or "MatchScheduled". The client words each type itself.
    public string Type { get; set; } = string.Empty;

    public int? TeamId { get; set; }
    public string? TeamName { get; set; }

    // Details for the wording, like "weekStart" ("2026-11-30") and "sentBy" (a username) on reminders, or
    // "matchId", "opponent", "date" and "by" (who made the change) on match notifications. Times are UTC.
    public Dictionary<string, string> Data { get; set; } = new();

    public DateTime CreatedAt { get; set; }

    // Null while unread.
    public DateTime? ReadAt { get; set; }
}

public class UnreadNotificationCountDto
{
    public int Count { get; set; }
}

// Where a team stands on reminding its players about one week's availability. Managers only.
public class AvailabilityReminderStatusDto
{
    public DateOnly WeekStart { get; set; }

    // Players (not coaches) who haven't filled in this week.
    public List<AvailabilityReminderPlayerDto> Missing { get; set; } = new();

    // How many of them a reminder would go to: everyone but the person asking, who doesn't remind themselves.
    public int OthersMissing { get; set; }

    // The last time a manager reminded them, and who. Null when nobody has yet.
    public DateTime? LastSentAt { get; set; }
    public string? LastSentBy { get; set; }

    // When the next reminder can be sent. Null when one can be sent now.
    public DateTime? NextAllowedAt { get; set; }
}

public class AvailabilityReminderPlayerDto
{
    public string UserId { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
}

public class SendAvailabilityReminderDto
{
    // The Monday of the week to remind players about.
    public DateOnly WeekStart { get; set; }
}

public class AvailabilityRemindersSentDto
{
    // How many players were reminded.
    public int Reminded { get; set; }
    public AvailabilityReminderStatusDto Status { get; set; } = new();
}

// Which kinds of notifications the user gets. Everything is on until they turn something off.
// Nullable only so a request that leaves one out is refused instead of quietly turning it off.
public class NotificationSettingsDto
{
    // The weekly reminder and the ones managers send.
    public bool? AvailabilityReminders { get; set; }
    // A new event or match.
    public bool? NewSchedule { get; set; }
    // An event or match moved or cancelled.
    public bool? ScheduleChanges { get; set; }
    // A match's result.
    public bool? Results { get; set; }
    // Being put in a match's lineup.
    public bool? Lineups { get; set; }
}
