using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

public interface IDemoImportService
{
    Result<DemoImportStatusDto> GetStatus();
    Task<Result<DemoImportPreviewDto>> PreviewAsync(string userId, int teamId, int matchId, PreviewDemoImportDto dto);
    Task<Result<MatchDto>> ApplyAsync(string userId, int teamId, int matchId, ApplyDemoImportDto dto);
    // For a match that isn't saved yet.
    Task<Result<DemoImportPreviewDto>> PreviewNewAsync(string userId, int teamId, PreviewDemoImportDto dto);
    Task<Result<MatchDto>> AddFromDemosAsync(string userId, int teamId, AddMatchFromDemosDto dto);
}
