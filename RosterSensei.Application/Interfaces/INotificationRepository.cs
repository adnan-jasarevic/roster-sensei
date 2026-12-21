using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;

namespace RosterSensei.Application.Interfaces;

public interface INotificationRepository
{
    // The user's notifications that aren't dismissed, newest first, leaving out teams they are no longer in.
    Task<List<(Notification Notification, string? TeamName)>> GetForUserAsync(string userId, int max, CancellationToken cancellationToken = default);

    // Counted the same way GetForUserAsync lists them.
    Task<int> CountUnreadAsync(string userId, CancellationToken cancellationToken = default);

    // False when the user has no such notification (or dismissed it). Marking a read one again is not an error.
    Task<bool> MarkReadAsync(string userId, int notificationId, DateTime now);
    Task MarkAllReadAsync(string userId, DateTime now);
    Task<bool> DismissAsync(string userId, int notificationId, DateTime now);

    // Of these keys, the ones each user already has a notification for, dismissed or not.
    Task<HashSet<(string UserId, string Key)>> GetExistingKeysAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default);

    // Adds a keyed notification unless the user already has one with that key. False when they had.
    Task<bool> AddOnceAsync(Notification notification);

    // Adds a keyed notification, or brings back the one with the same key as new and unread.
    Task AddOrRenewAsync(Notification notification);

    // Deletes read or dismissed notifications created before readBefore, and any created before anyBefore.
    Task<int> DeleteOldAsync(DateTime readBefore, DateTime anyBefore, CancellationToken cancellationToken = default);

    // Adds the notification for each of these users. With a Key, a user who already has one with that key gets
    // it back as new and unread instead of a second one. Meant to run inside the write it is about.
    Task AddForUsersAsync(IReadOnlyCollection<string> userIds, Notification notification);

    // Members of the team who haven't turned this kind of notification off.
    Task<List<string>> GetRecipientsAsync(int teamId, NotificationCategory category);

    // The user's display name, or null when there is no such user.
    Task<string?> GetUsernameAsync(string userId);

    // The name of one of the team's event types, or null when it's gone.
    Task<string?> GetEventTypeNameAsync(int teamId, int eventTypeId);

    // Null when the user never changed their settings, which means everything is on.
    Task<NotificationSettings?> GetSettingsAsync(string userId, CancellationToken cancellationToken = default);

    // Saves the user's settings, adding their row the first time.
    Task SaveSettingsAsync(NotificationSettings settings);

    // Every player membership (not coaches) on every team, leaving out players who turned availability reminders off.
    Task<List<(int TeamId, string UserId)>> GetAllPlayersAsync(CancellationToken cancellationToken = default);

    Task<AvailabilityNudge?> GetNudgeAsync(int teamId, DateOnly weekStart, CancellationToken cancellationToken = default);

    // Records a reminder for the team's week unless one was sent after notBefore. False when one was:
    // checked in the write itself, so two managers clicking at once can't both send.
    Task<bool> TryClaimNudgeAsync(int teamId, DateOnly weekStart, string userId, DateTime now, DateTime notBefore);
}
