using RosterSensei.Domain.Entities;

namespace RosterSensei.Application.Interfaces;

public enum OpponentWriteOutcome
{
    Done,
    NotFound,
    // Someone else changed the opponent first.
    Conflict,
    // Another opponent already has this name.
    NameTaken,
    // The notes of both opponents together are over the limit.
    NotesTooLong
}

public interface IOpponentRepository
{
    // Every opponent of the team with its names. Matches come with their maps only.
    Task<List<Opponent>> GetByTeamAsync(int teamId, CancellationToken cancellationToken = default);

    // Saves a new name and notes. A new name goes onto the opponent's matches too, and the old one keeps
    // meaning this opponent. Run these inside WriteAsManagerAsync.
    Task<OpponentWriteOutcome> UpdateAsync(int teamId, int opponentId, string name, string? notes, int expectedVersion);

    // Moves everything of one opponent to another, its names included, and removes it.
    Task<OpponentWriteOutcome> MergeAsync(int teamId, int opponentId, int intoOpponentId);

    // Stops another name from counting as this opponent. Matches already saved stay with it.
    Task<OpponentWriteOutcome> RemoveNameAsync(int teamId, int opponentId, int nameId);
}
