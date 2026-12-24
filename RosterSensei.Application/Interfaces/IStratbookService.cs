using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

public interface IStratbookService
{
    Task<Result<StratbookDto>> GetAsync(string userId, int teamId, CancellationToken cancellationToken = default);
    Task<Result<int>> AddStratAsync(string userId, int teamId, SaveStratDto dto);
    Task<Result<string>> UpdateStratAsync(string userId, int teamId, int stratId, SaveStratDto dto);
    Task<Result<string>> DeleteStratAsync(string userId, int teamId, int stratId);
    Task<Result<List<StratNoteDto>>> GetNotesAsync(string userId, int teamId, int stratId, CancellationToken cancellationToken = default);
    Task<Result<StratNoteDto>> AddNoteAsync(string userId, int teamId, int stratId, AddStratNoteDto dto);
    Task<Result<string>> DeleteNoteAsync(string userId, int teamId, int stratId, int noteId);
    Task<Result<string>> SavePositionsAsync(string userId, int teamId, SaveStratPositionsDto dto);
    Task<Result<string>> AddRoundTypeAsync(string userId, int teamId, AddStratRoundTypeDto dto);
    Task<Result<string>> DeleteRoundTypeAsync(string userId, int teamId, int roundTypeId);
}
