using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

public interface ICalendarFeedService
{
    Task<Result<List<CalendarFeedDto>>> GetAsync(string userId, int teamId, CancellationToken cancellationToken = default);
    Task<Result<CalendarFeedDto>> CreateAsync(string userId, int teamId, SaveCalendarFeedDto dto);
    Task<Result<CalendarFeedDto>> UpdateAsync(string userId, int teamId, int feedId, SaveCalendarFeedDto dto);
    Task<Result<string>> DeleteAsync(string userId, int teamId, int feedId, bool keepEvents);
    // Run by the app whenever the calendar is opened; syncs the links that are due.
    Task<Result<CalendarSyncResultDto>> SyncDueAsync(string userId, int teamId);
    Task<Result<CalendarFeedDto>> SyncNowAsync(string userId, int teamId, int feedId);
    // One-time import from a link: reads it once, like an uploaded file, and keeps nothing linked.
    Task<Result<CalendarImportResultDto>> ImportLinkAsync(string userId, int teamId, ImportCalendarLinkDto dto);
}
