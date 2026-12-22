using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;

namespace RosterSensei.Application.Services;

public class OpponentService : IOpponentService
{
    public const int RecentResults = 5;

    private const string ForbiddenMessage = "Only the team Owner, Captain, Officers or Coaches can change opponents.";
    private const string NotFoundMessage = "Opponent was not found. It may have been merged with another one.";

    private readonly IOpponentRepository _opponents;
    private readonly ITeamRepository _teams;

    public OpponentService(IOpponentRepository opponents, ITeamRepository teams)
    {
        _opponents = opponents;
        _teams = teams;
    }

    public async Task<Result<List<OpponentDto>>> GetAsync(string userId, int teamId, CancellationToken cancellationToken = default)
    {
        if (await _teams.GetTeamMemberAsync(teamId, userId, cancellationToken) == null)
            return Result<List<OpponentDto>>.Forbidden("You don't have access to the opponents of this team.");

        var opponents = await _opponents.GetByTeamAsync(teamId, cancellationToken);
        return Result<List<OpponentDto>>.SuccessResult(opponents
            // A name that was corrected on its only match leaves an opponent with nothing to show.
            .Where(o => o.Matches.Count > 0 || o.Notes != null)
            .OrderBy(o => o.Name, StringComparer.OrdinalIgnoreCase)
            .Select(ToDto)
            .ToList());
    }

    public Task<Result<string>> UpdateAsync(string userId, int teamId, int opponentId, UpdateOpponentDto dto)
    {
        var notes = string.IsNullOrWhiteSpace(dto.Notes) ? null : dto.Notes.Trim();
        return WriteAsync(userId, teamId, "Opponent saved.",
            () => _opponents.UpdateAsync(teamId, opponentId, dto.Name.Trim(), notes, dto.Version));
    }

    public async Task<Result<string>> MergeAsync(string userId, int teamId, int opponentId, MergeOpponentDto dto)
    {
        if (opponentId == dto.IntoOpponentId)
            return Result<string>.Failure("Pick another opponent to merge with.");
        return await WriteAsync(userId, teamId, "Opponents merged.",
            () => _opponents.MergeAsync(teamId, opponentId, dto.IntoOpponentId));
    }

    public Task<Result<string>> RemoveNameAsync(string userId, int teamId, int opponentId, int nameId) =>
        WriteAsync(userId, teamId, "Name removed.", () => _opponents.RemoveNameAsync(teamId, opponentId, nameId));

    private async Task<Result<string>> WriteAsync(string userId, int teamId, string done, Func<Task<OpponentWriteOutcome>> action)
    {
        var write = await _teams.WriteAsManagerAsync(teamId, userId, action);
        if (!write.Done)
            return ManagerWriteResults.Failure<string>(write.Outcome, ForbiddenMessage);
        return write.Value switch
        {
            OpponentWriteOutcome.Done => Result<string>.SuccessResult(done),
            OpponentWriteOutcome.Conflict => Result<string>.Conflict("Someone else changed this opponent while you were editing it. Cancel and edit again to see their changes."),
            OpponentWriteOutcome.NameTaken => Result<string>.Failure("Another opponent already has this name. Merge the two instead."),
            OpponentWriteOutcome.NotesTooLong => Result<string>.Failure($"Together, the scouting notes of both opponents are over {OpponentLimits.MaxNotesLength:N0} characters. Shorten them first."),
            _ => Result<string>.NotFound(NotFoundMessage)
        };
    }

    private static OpponentDto ToDto(Opponent opponent)
    {
        var ownKey = OpponentName.KeyOf(opponent.Name);
        var finished = opponent.Matches.Where(m => m.HasResult).OrderByDescending(DateOf).ThenByDescending(m => m.Id).ToList();
        return new OpponentDto
        {
            Id = opponent.Id,
            Name = opponent.Name,
            OtherNames = opponent.Names
                .Where(n => n.Key != ownKey)
                .OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase)
                .Select(n => new OpponentOtherNameDto { Id = n.Id, Name = n.Name })
                .ToList(),
            Notes = opponent.Notes,
            Played = finished.Count,
            Wins = finished.Count(m => m.Outcome == MatchOutcome.Win),
            Losses = finished.Count(m => m.Outcome == MatchOutcome.Loss),
            Draws = finished.Count(m => m.Outcome == MatchOutcome.Draw),
            RecentResults = finished.Take(RecentResults).Select(m => new OpponentResultDto
            {
                MatchId = m.Id,
                Date = DateOf(m),
                Type = m.Type.ToString(),
                Tournament = m.Tournament,
                FinalScore = m.FinalScore!,
                MatchOutcome = m.Outcome!.Value.ToString()
            }).ToList(),
            Upcoming = opponent.Matches
                .Where(m => m.Status == MatchStatus.Scheduled && m.ScheduledDate > DateTime.UtcNow)
                .OrderBy(m => m.ScheduledDate)
                .Select(m => new OpponentUpcomingMatchDto { MatchId = m.Id, Date = m.ScheduledDate, Type = m.Type.ToString(), Tournament = m.Tournament })
                .ToList(),
            Maps = finished
                .SelectMany(m => m.Maps)
                .Where(m => m.OurScore.HasValue && m.OpponentScore.HasValue)
                .GroupBy(m => m.MapName)
                .Select(g => ToMapStats(g.Key, g.ToList()))
                .OrderByDescending(m => m.Played)
                .ThenBy(m => m.MapName)
                .ToList(),
            Version = opponent.Version
        };
    }

    private static DateTime DateOf(Match match) => match.PlayedDate ?? match.ScheduledDate;

    private static MapStatsDto ToMapStats(string name, List<MatchMap> maps)
    {
        var wins = maps.Count(m => m.OurScore > m.OpponentScore);
        return new MapStatsDto
        {
            MapName = name,
            Played = maps.Count,
            Wins = wins,
            Losses = maps.Count(m => m.OurScore < m.OpponentScore),
            Draws = maps.Count(m => m.OurScore == m.OpponentScore),
            RoundsWon = maps.Sum(m => m.OurScore!.Value),
            RoundsLost = maps.Sum(m => m.OpponentScore!.Value),
            WinRatePercentage = (int)Math.Round((double)wins / maps.Count * 100)
        };
    }
}
