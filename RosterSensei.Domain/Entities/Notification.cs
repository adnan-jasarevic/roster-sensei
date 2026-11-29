using RosterSensei.Domain.Enums;

namespace RosterSensei.Domain.Entities;

// Something shown in the user's notification bell. Invites aren't notifications: they have their own
// lifecycle (TeamInvite) and the bell lists them next to these.
public class Notification
{
    public int Id { get; set; }

    public string UserId { get; set; } = string.Empty;

    // The team it is about. A notification about a team the user has left is no longer shown.
    public int? TeamId { get; set; }
    public Team? Team { get; set; }

    public NotificationType Type { get; set; }

    // Details for the client to word the notification with, as a JSON object of strings
    // (e.g. {"weekStart":"2026-11-30"}).
    public string Data { get; set; } = "{}";

    // Set for a notification that must only exist once, like the weekly reminder for one team and week.
    // Unique per user, so a restart or a second API instance can't send it twice.
    public string? Key { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAt { get; set; }

    // Dismissed ones stay until the cleanup deletes them, so their Key still stops a resend.
    public DateTime? DismissedAt { get; set; }
}

public static class NotificationLimits
{
    public const int MaxDataLength = 1000;
    public const int MaxKeyLength = 100;
}
