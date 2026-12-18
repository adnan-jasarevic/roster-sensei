using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;

namespace RosterSensei.Application.Services;

public class AdminStatsService : IAdminStatsService
{
    // 12 whole weeks, so the page can show them per day or per week.
    public const int SignUpDays = 84;

    private readonly IAdminStatsRepository _stats;
    private readonly TimeProvider _time;

    public AdminStatsService(IAdminStatsRepository stats, TimeProvider time)
    {
        _stats = stats;
        _time = time;
    }

    public async Task<AdminStatsDto> GetAsync(CancellationToken cancellationToken = default)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var firstDay = now.Date.AddDays(1 - SignUpDays);

        var (accounts, withoutDate) = await _stats.CountAccountsAsync(cancellationToken);
        var perDay = (await _stats.GetSignUpsAsync(firstDay, cancellationToken)).CountBy(at => at.Date).ToDictionary();

        return new AdminStatsDto
        {
            Accounts = accounts,
            AccountsWithoutDate = withoutDate,
            SignUps = Enumerable.Range(0, SignUpDays)
                .Select(i => firstDay.AddDays(i))
                .Select(day => new DailyCountDto { Date = DateOnly.FromDateTime(day), Count = perDay.GetValueOrDefault(day) })
                .ToList(),
            Teams = await _stats.CountTeamsAsync(cancellationToken),
            ActiveTeams7Days = await _stats.CountActiveTeamsAsync(now.AddDays(-7), cancellationToken),
            ActiveTeams30Days = await _stats.CountActiveTeamsAsync(now.AddDays(-30), cancellationToken),
            Demos = await _stats.CountDemosAsync(cancellationToken: cancellationToken),
            Demos30Days = await _stats.CountDemosAsync(now.AddDays(-30), cancellationToken)
        };
    }
}
