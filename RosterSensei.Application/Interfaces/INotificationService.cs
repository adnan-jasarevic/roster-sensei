using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

public interface INotificationService
{
    Task<List<NotificationDto>> GetMineAsync(string userId, CancellationToken cancellationToken = default);
    Task<UnreadNotificationCountDto> GetUnreadCountAsync(string userId, CancellationToken cancellationToken = default);
    Task<Result<string>> MarkReadAsync(string userId, int notificationId);
    Task<Result<string>> MarkAllReadAsync(string userId);
    Task<Result<string>> DismissAsync(string userId, int notificationId);

    Task<NotificationSettingsDto> GetSettingsAsync(string userId, CancellationToken cancellationToken = default);
    Task<Result<NotificationSettingsDto>> SaveSettingsAsync(string userId, NotificationSettingsDto dto);

    // Deletes old notifications (see AvailabilityReminders.KeepRead and KeepAny). Returns how many.
    Task<int> DeleteOldAsync(CancellationToken cancellationToken = default);
}

public interface IAvailabilityReminderService
{
    // Sends the weekly reminder to every player who is in the reminder window and hasn't filled in the
    // coming week. Safe to run again at any time. Returns how many were sent.
    Task<int> SendWeeklyRemindersAsync(CancellationToken cancellationToken = default);

    Task<Result<AvailabilityReminderStatusDto>> GetStatusAsync(string userId, int teamId, DateOnly weekStart, CancellationToken cancellationToken = default);

    // A manager reminds the players missing the week. Limited per team and week.
    Task<Result<AvailabilityRemindersSentDto>> RemindAsync(string userId, int teamId, DateOnly weekStart);
}
