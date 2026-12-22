using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

public interface IOpponentService
{
    Task<Result<List<OpponentDto>>> GetAsync(string userId, int teamId, CancellationToken cancellationToken = default);
    Task<Result<string>> UpdateAsync(string userId, int teamId, int opponentId, UpdateOpponentDto dto);
    Task<Result<string>> MergeAsync(string userId, int teamId, int opponentId, MergeOpponentDto dto);
    Task<Result<string>> RemoveNameAsync(string userId, int teamId, int opponentId, int nameId);
}
