namespace RosterSensei.Domain.Enums;

// What a notification is about. The client words each type itself, from the type and its data.
public enum NotificationType
{
    // The weekly reminder to fill in availability for the coming week.
    AvailabilityReminder = 1,
    // A manager asked the players missing a week's availability to fill it in.
    AvailabilityNudge = 2,

    // An event was added to the team's calendar.
    EventScheduled = 3,
    // An event's time changed.
    EventMoved = 4,
    // An event was deleted.
    EventCancelled = 5,

    // A match was scheduled.
    MatchScheduled = 6,
    // A scheduled match's time changed.
    MatchMoved = 7,
    // A scheduled match was cancelled.
    MatchCancelled = 8,
    // A match got its result.
    MatchResult = 9,
    // The user was put in an upcoming match's lineup.
    LineupAdded = 10
}

// The kinds of notifications a user can turn off on the Account page. Each covers one or more types.
public enum NotificationCategory
{
    AvailabilityReminders,
    NewSchedule,
    ScheduleChanges,
    Results,
    Lineups
}

public static class NotificationTypes
{
    public static NotificationCategory CategoryOf(this NotificationType type) => type switch
    {
        NotificationType.AvailabilityReminder or NotificationType.AvailabilityNudge => NotificationCategory.AvailabilityReminders,
        NotificationType.EventScheduled or NotificationType.MatchScheduled => NotificationCategory.NewSchedule,
        NotificationType.EventMoved or NotificationType.EventCancelled
            or NotificationType.MatchMoved or NotificationType.MatchCancelled => NotificationCategory.ScheduleChanges,
        NotificationType.MatchResult => NotificationCategory.Results,
        NotificationType.LineupAdded => NotificationCategory.Lineups,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };
}
