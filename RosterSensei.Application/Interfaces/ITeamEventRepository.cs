using RosterSensei.Domain.Entities;

namespace RosterSensei.Application.Interfaces;

public interface ITeamEventRepository
{
    // Events that overlap the [from, to) range.
    Task<List<TeamEvent>> GetEventsAsync(int teamId, DateTime from, DateTime to, CancellationToken cancellationToken = default);
    Task<TeamEvent?> GetByIdAsync(int teamId, int eventId);
    // Returns null when the save failed because the event's type was removed in the meantime.
    Task<TeamEvent?> AddAsync(TeamEvent teamEvent);

    Task<int> CountAsync(int teamId);
    // Saves an edit made from expectedVersion and moves the event to the next version.
    // Returns false when the event was changed or deleted by another request in the meantime,
    // or its new type was removed.
    Task<bool> UpdateAsync(TeamEvent teamEvent, int expectedVersion);

    // Saves events copied in from a calendar file, skipping any whose ImportKey the team already has.
    // Nothing is saved when the new ones would take the team past maxEvents.
    Task<EventImportOutcome> ImportAsync(int teamId, IReadOnlyList<TeamEvent> events, int maxEvents);

    Task<bool> EventTypeExistsAsync(int teamId, int typeId);

    // The first off day that overlaps [start, end), if any.
    Task<TeamOffDay?> GetOverlappingOffDayAsync(int teamId, DateTime start, DateTime end);

    // Returns false when the event was deleted by another request in the meantime.
    Task<bool> DeleteAsync(int teamId, int eventId);
}

// Conflict: the save failed because another request got there first (the same events imported at the same
// moment, or the event type was removed). Running the import again sorts it out.
public sealed record EventImportOutcome(int Added, int AlreadyThere, int? RoomLeft, bool Conflict)
{
    public bool Full => RoomLeft != null;
}
