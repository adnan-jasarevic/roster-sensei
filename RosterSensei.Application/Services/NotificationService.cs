using System.Text.Json;
using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;

namespace RosterSensei.Application.Services;

public class NotificationService : INotificationService
{
    // The bell shows this many at most; older ones are cleaned up over time anyway.
    public const int MaxListed = 50;

    private readonly INotificationRepository _notifications;
    private readonly TimeProvider _time;

    public NotificationService(INotificationRepository notifications, TimeProvider time)
    {
        _notifications = notifications;
        _time = time;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public async Task<List<NotificationDto>> GetMineAsync(string userId, CancellationToken cancellationToken = default)
    {
        var notifications = await _notifications.GetForUserAsync(userId, MaxListed, cancellationToken);
        return notifications.Select(n => new NotificationDto
        {
            Id = n.Notification.Id,
            Type = n.Notification.Type.ToString(),
            TeamId = n.Notification.TeamId,
            TeamName = n.TeamName,
            Data = NotificationData.Read(n.Notification.Data),
            CreatedAt = n.Notification.CreatedAt,
            ReadAt = n.Notification.ReadAt
        }).ToList();
    }

    public async Task<UnreadNotificationCountDto> GetUnreadCountAsync(string userId, CancellationToken cancellationToken = default) =>
        new() { Count = await _notifications.CountUnreadAsync(userId, cancellationToken) };

    public async Task<Result<string>> MarkReadAsync(string userId, int notificationId)
    {
        if (!await _notifications.MarkReadAsync(userId, notificationId, Now))
            return Result<string>.NotFound("Notification not found.");
        return Result<string>.SuccessResult("Marked as read.");
    }

    public async Task<Result<string>> MarkAllReadAsync(string userId)
    {
        await _notifications.MarkAllReadAsync(userId, Now);
        return Result<string>.SuccessResult("All notifications marked as read.");
    }

    public async Task<Result<string>> DismissAsync(string userId, int notificationId)
    {
        if (!await _notifications.DismissAsync(userId, notificationId, Now))
            return Result<string>.NotFound("Notification not found.");
        return Result<string>.SuccessResult("Notification dismissed.");
    }

    public async Task<NotificationSettingsDto> GetSettingsAsync(string userId, CancellationToken cancellationToken = default) =>
        ToDto(await _notifications.GetSettingsAsync(userId, cancellationToken) ?? new NotificationSettings { UserId = userId });

    public async Task<Result<NotificationSettingsDto>> SaveSettingsAsync(string userId, NotificationSettingsDto dto)
    {
        // The validator already refused a request that leaves one out.
        var settings = new NotificationSettings
        {
            UserId = userId,
            AvailabilityReminders = dto.AvailabilityReminders ?? true,
            NewSchedule = dto.NewSchedule ?? true,
            ScheduleChanges = dto.ScheduleChanges ?? true,
            Results = dto.Results ?? true,
            Lineups = dto.Lineups ?? true,
            UpdatedAt = Now
        };
        await _notifications.SaveSettingsAsync(settings);
        return Result<NotificationSettingsDto>.SuccessResult(ToDto(settings));
    }

    private static NotificationSettingsDto ToDto(NotificationSettings settings) => new()
    {
        AvailabilityReminders = settings.AvailabilityReminders,
        NewSchedule = settings.NewSchedule,
        ScheduleChanges = settings.ScheduleChanges,
        Results = settings.Results,
        Lineups = settings.Lineups
    };

    public Task<int> DeleteOldAsync(CancellationToken cancellationToken = default) =>
        _notifications.DeleteOldAsync(Now - AvailabilityReminders.KeepRead, Now - AvailabilityReminders.KeepAny, cancellationToken);
}

// A notification's Data column: a flat JSON object of strings.
public static class NotificationData
{
    public static string Write(Dictionary<string, string> data) => JsonSerializer.Serialize(data);

    // Bad or missing data reads as empty, so one broken row can't break the whole bell.
    public static Dictionary<string, string> Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new();
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new();
        }
        catch (JsonException)
        {
            return new();
        }
    }
}
