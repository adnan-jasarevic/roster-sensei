using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;

namespace RosterSensei.Application.Interfaces;

public enum StratWriteOutcome
{
    Done,
    NotFound,
    // Someone else changed the strat first.
    Conflict,
    // The team reached a limit (strats, notes on one strat, or round types).
    Full,
    // The round type isn't a premade one or one of the team's own.
    UnknownRoundType,
    // The team already has a round type with this name.
    NameTaken,
    // Strats still use the round type.
    InUse,
    // The writer isn't on the team (any more).
    NotMember,
    // Someone given a position isn't on the team (any more).
    UnknownPlayer
}

public record StratbookData(
    List<(Strat Strat, int NoteCount)> Strats,
    List<StratRoundType> CustomRoundTypes,
    List<StratPosition> Positions,
    List<StratPlayer> Players);

public record StratPlayer(MapSide Side, int Slot, string UserId, string Username);

// One side's five position names and who plays them. Null player IDs leave who plays what as it is.
public record StratSidePositions(MapSide Side, IReadOnlyList<string> Names, IReadOnlyList<string?>? PlayerIds);

public record StratNoteWithAuthor(StratNote Note, string AuthorName);

public interface IStratRepository
{
    Task<StratbookData> GetAsync(int teamId, CancellationToken cancellationToken = default);

    // Null when the strat isn't the team's.
    Task<List<StratNoteWithAuthor>?> GetNotesAsync(int teamId, int stratId, CancellationToken cancellationToken = default);

    // The writes below run inside WriteAsManagerAsync. Each one takes the team's lock first, so changes to one
    // team's stratbook run one at a time and the limits and round type checks can't be raced past.
    Task<(StratWriteOutcome Outcome, int Id)> AddAsync(int teamId, Strat strat);
    Task<StratWriteOutcome> UpdateAsync(int teamId, int stratId, Strat values, int expectedVersion);
    Task<StratWriteOutcome> DeleteAsync(int teamId, int stratId);
    // Saves the given sides together or not at all.
    Task<StratWriteOutcome> SavePositionsAsync(int teamId, IReadOnlyList<StratSidePositions> sides);
    Task<StratWriteOutcome> AddRoundTypeAsync(int teamId, string name);
    Task<StratWriteOutcome> DeleteRoundTypeAsync(int teamId, int roundTypeId);
    // Any note of the strat. For managers.
    Task<StratWriteOutcome> DeleteNoteAsync(int teamId, int stratId, int noteId);

    // Runs on its own: any member may add a note, so it checks membership itself in the same transaction.
    Task<(StratWriteOutcome Outcome, StratNoteWithAuthor? Note)> AddNoteAsync(int teamId, int stratId, string userId, string text);

    // Only a note the user wrote, while they're on the team.
    Task<StratWriteOutcome> DeleteOwnNoteAsync(int teamId, int stratId, int noteId, string userId);
}
