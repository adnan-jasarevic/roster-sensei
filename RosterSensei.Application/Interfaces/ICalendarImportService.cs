using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

public interface ICalendarImportService
{
    Task<Result<CalendarImportResultDto>> ImportAsync(string userId, int teamId, ImportCalendarEventsDto dto);
}
