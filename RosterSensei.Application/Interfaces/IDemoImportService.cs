using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

public interface IDemoImportService
{
    Result<DemoImportStatusDto> GetStatus();
    Task<Result<DemoImportPreviewDto>> PreviewAsync(string userId, int teamId, int matchId, PreviewDemoImportDto dto);
    Task<Result<MatchDto>> ApplyAsync(string userId, int teamId, int matchId, ApplyDemoImportDto dto);
}
