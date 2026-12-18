using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

public interface IAdminStatsService
{
    Task<AdminStatsDto> GetAsync(CancellationToken cancellationToken = default);
}
