namespace RosterSensei.Domain.Enums;

// What a notification is about. The client words each type itself, from the type and its data.
public enum NotificationType
{
    // The weekly reminder to fill in availability for the coming week.
    AvailabilityReminder = 1,
    // A manager asked the players missing a week's availability to fill it in.
    AvailabilityNudge = 2
}
