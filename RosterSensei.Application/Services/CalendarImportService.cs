using System.Security.Cryptography;
using System.Text;
using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;

namespace RosterSensei.Application.Services;

// Copies events from another calendar (a Google Calendar export, or any .ics file) into a team's calendar.
// The file is read in the browser; this saves what it found, one batch at a time, under the team's
// "Imported" type.
public class CalendarImportService : ICalendarImportService
{
    // A lost race (two imports of the same file at once, or the type removed mid-import) is retried this often.
    private const int MaxAttempts = 3;

    private const string ForbiddenMessage = "Only the team Owner, Captain, Officers or Coaches can import a calendar.";

    private readonly ITeamEventRepository _eventRepository;
    private readonly ITeamEventTypeRepository _typeRepository;
    private readonly ITeamRepository _teamRepository;

    public CalendarImportService(ITeamEventRepository eventRepository, ITeamEventTypeRepository typeRepository, ITeamRepository teamRepository)
    {
        _eventRepository = eventRepository;
        _typeRepository = typeRepository;
        _teamRepository = teamRepository;
    }

    public async Task<Result<CalendarImportResultDto>> ImportAsync(string userId, int teamId, ImportCalendarEventsDto dto)
    {
        var member = await _teamRepository.GetTeamMemberAsync(teamId, userId);
        if (member == null || !member.CanManageTeam)
            return Result<CalendarImportResultDto>.Forbidden(ForbiddenMessage);

        for (var attempt = 1; ; attempt++)
        {
            var type = await GetOrCreateImportTypeAsync(teamId, userId);
            if (!type.Success)
                return Result<CalendarImportResultDto>.Failure(type.ErrorMessage!, type.ErrorType);

            // Fresh entities each attempt: a failed save leaves the old ones detached with stale ids.
            var events = dto.Events.Select(e => ToEntity(e, teamId, userId, type.Data!.Id)).ToList();

            // Events land on off days too: like an event that was already there when the day was marked,
            // they show as cancelled instead of being dropped from the history.
            var write = await _teamRepository.WriteAsManagerAsync(teamId, userId,
                () => _eventRepository.ImportAsync(teamId, events, TeamLimits.MaxEvents));
            if (!write.Done && write.Outcome == WriteOutcome.Rejected)
                return Result<CalendarImportResultDto>.Forbidden(ForbiddenMessage);

            if (write.Done && !write.Value.Conflict)
            {
                var outcome = write.Value;
                if (outcome.Full)
                    return Result<CalendarImportResultDto>.Failure(FullMessage(outcome.RoomLeft!.Value));

                return Result<CalendarImportResultDto>.SuccessResult(new CalendarImportResultDto
                {
                    Added = outcome.Added,
                    AlreadyThere = outcome.AlreadyThere,
                    EventTypeId = type.Data!.Id,
                    EventTypeName = type.Data.Name
                });
            }

            if (attempt == MaxAttempts)
                return Result<CalendarImportResultDto>.Conflict(ManagerWriteResults.ConflictMessage);
        }
    }

    // The team's "Imported" type, found by its preset so a renamed one is still used. Made on the first import,
    // or again after the team removed it. A team with no room for another type gets its events under "Other".
    private async Task<Result<TeamEventType>> GetOrCreateImportTypeAsync(int teamId, string userId)
    {
        var name = EventTypeCatalog.Get(EventTypePreset.Imported).Name;

        for (var attempt = 1; ; attempt++)
        {
            var types = await _typeRepository.GetByTeamAsync(teamId);
            var existing = types.FirstOrDefault(t => t.Preset == EventTypePreset.Imported)
                // A custom type the team already called "Imported".
                ?? types.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
                return Result<TeamEventType>.SuccessResult(existing);

            if (types.Count >= TeamLimits.MaxEventTypes)
            {
                var other = types.FirstOrDefault(t => t.IsOther);
                return other != null
                    ? Result<TeamEventType>.SuccessResult(other)
                    : Result<TeamEventType>.Failure("This team has no event type to put imported events under.");
            }

            var type = EventTypeCatalog.Create(EventTypePreset.Imported);
            type.TeamId = teamId;
            var write = await _teamRepository.WriteAsManagerAsync(teamId, userId, () => _typeRepository.AddAsync(type));
            if (!write.Done && write.Outcome == WriteOutcome.Rejected)
                return Result<TeamEventType>.Forbidden(ForbiddenMessage);
            if (write.Done && write.Value == WriteOutcome.Done)
                return Result<TeamEventType>.SuccessResult(type);

            // A simultaneous import made the type first; the next round finds it.
            if (attempt == MaxAttempts)
                return Result<TeamEventType>.Conflict(ManagerWriteResults.ConflictMessage);
        }
    }

    private static TeamEvent ToEntity(ImportedCalendarEventDto e, int teamId, string userId, int typeId) => new()
    {
        TeamId = teamId,
        CreatedByUserId = userId,
        EventTypeId = typeId,
        Title = e.Title?.Trim() ?? string.Empty,
        Description = string.IsNullOrWhiteSpace(e.Description) ? null : e.Description.Trim(),
        StartTime = e.StartTime.ToUniversalTime(),
        EndTime = e.EndTime.ToUniversalTime(),
        ImportKey = ImportKeyFor(e.SourceId)
    };

    // Fixed length whatever the file put in its UIDs.
    public static string ImportKeyFor(string sourceId) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sourceId)));

    private static string FullMessage(int roomLeft) => roomLeft == 0
        ? TeamLimits.EventsFull
        : $"This would go over the team's limit of {TeamLimits.MaxEvents:N0} calendar events. There's room for {roomLeft:N0} more. Delete old events, or import a smaller part of the calendar.";
}
