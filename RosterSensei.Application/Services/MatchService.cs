using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;

namespace RosterSensei.Application.Services;

public class MatchService : IMatchService
{
    private readonly IMatchRepository _matchRepository;
    private readonly ITeamRepository _teamRepository;
    private readonly IIdentityService _identityService;
    private readonly ITeamNotifier _notifier;

    public MatchService(IMatchRepository matchRepository, ITeamRepository teamRepository, IIdentityService identityService, ITeamNotifier notifier)
    {
        _matchRepository = matchRepository;
        _teamRepository = teamRepository;
        _identityService = identityService;
        _notifier = notifier;
    }

    public async Task<Result<MatchDto>> AddMatchAsync(string userId, int teamId, CreateMatchDto dto)
    {
        var team = await _teamRepository.GetByIdAsync(teamId);
        if (team == null)
            return Result<MatchDto>.NotFound("Team was not found.");

        var member = team.Members.FirstOrDefault(m => m.UserId == userId);
        if (member == null || !member.CanManageTeam)
            return Result<MatchDto>.Forbidden(AddForbiddenMessage);

        var maps = ToMaps(dto.Maps);

        var (ourScore, opponentScore) = MatchScores.FromMaps(maps, dto.BestOf) ?? (dto.OurScore, dto.OpponentScore);

        // Who played, with their ratings, saved together with the result.
        var lineup = ToParticipations(dto.Lineup ?? new List<LineupPlayerDto>());
        if (lineup.Any(p => !team.Members.Any(m => m.UserId == p.UserId)))
            return Result<MatchDto>.Failure("Every player in the lineup must be a member of the team.");
        if (lineup.Any(p => team.Members.Any(m => m.UserId == p.UserId && !m.Role.CanPlay())))
            return Result<MatchDto>.Failure(CoachInLineupMessage);

        var coaches = MatchCoachList.Build(dto.Coaches ?? new List<MatchCoachDto>(), team);
        if (coaches == null)
            return Result<MatchDto>.Failure(MatchCoachList.NotTeamMemberMessage);

        var newMatch = new Match
        {
            TeamId = teamId,
            OpponentName = dto.OpponentName,
            Tournament = dto.Tournament,
            ScheduledDate = dto.ScheduledDate,
            PlayedDate = dto.PlayedDate,
            Status = dto.Status,
            Type = dto.Type,
            OurScore = ourScore,
            OpponentScore = opponentScore,
            BestOf = dto.BestOf,
            Maps = maps,
            Notes = dto.Notes,
            Participations = lineup,
            Coaches = coaches
        };

        // Counted inside the manager write, so one person's adds run one at a time and can't overshoot the limit.
        var write = await _teamRepository.WriteAsManagerAsync(teamId, userId, async () =>
        {
            if (await _matchRepository.CountAsync(teamId) >= TeamLimits.MaxMatches)
                return null;
            var added = await _matchRepository.AddAsync(newMatch);
            await _notifier.MatchSavedAsync(userId, null, added);
            return added;
        });
        if (!write.Done)
            return ManagerWriteResults.Failure<MatchDto>(write.Outcome, AddForbiddenMessage);
        if (write.Value == null)
            return Result<MatchDto>.Failure(TeamLimits.MatchesFull);
        var savedMatch = write.Value;

        var usernames = await _identityService.GetUsernamesByIdsAsync(UserIdsOf(savedMatch));
        var resultDto = MapToDto(savedMatch, usernames);
        return Result<MatchDto>.SuccessResult(resultDto);
    }

    private const string CoachInLineupMessage = "Coaches can't be put in a lineup.";
    private const string AddForbiddenMessage = "Only the team Owner, Captain, Officers or Coaches can add matches.";
    private const string EditForbiddenMessage = "Only the team Owner, Captain, Officers or Coaches can edit matches.";
    private const string LineupForbiddenMessage = "Only the team Owner, Captain, Officers or Coaches can set a lineup.";

    private const string EditConflictMessage =
        "Someone else changed this match while you were editing it. Open it again to see their changes.";

    public async Task<Result<MatchDto>> UpdateMatchAsync(string userId, int teamId, int matchId, UpdateMatchDto dto)
    {
        var team = await _teamRepository.GetByIdAsync(teamId);
        if (team == null)
            return Result<MatchDto>.NotFound("Team was not found.");

        var member = team.Members.FirstOrDefault(m => m.UserId == userId);
        if (member == null || !member.CanManageTeam)
            return Result<MatchDto>.Forbidden(EditForbiddenMessage);

        var match = await _matchRepository.GetForEditAsync(teamId, matchId);
        if (match == null)
            return Result<MatchDto>.NotFound("Match was not found.");
        if (match.Version != dto.Version)
            return Result<MatchDto>.Conflict(EditConflictMessage);

        // A sent lineup replaces the old one. New players must be members who aren't Coaches;
        // players already in it keep their place even if they left or became a Coach.
        List<MatchParticipation>? lineup = null;
        if (dto.Lineup != null)
        {
            lineup = ToParticipations(dto.Lineup);
            var existing = match.Participations.Select(p => p.UserId).ToHashSet();
            var newcomers = lineup.Where(p => !existing.Contains(p.UserId)).ToList();
            if (newcomers.Any(p => !team.Members.Any(m => m.UserId == p.UserId)))
                return Result<MatchDto>.Failure("Every player in the lineup must be a member of the team.");
            if (newcomers.Any(p => team.Members.Any(m => m.UserId == p.UserId && !m.Role.CanPlay())))
                return Result<MatchDto>.Failure(CoachInLineupMessage);
        }

        List<MatchCoach>? coaches = null;
        if (dto.Coaches != null)
        {
            coaches = MatchCoachList.Build(dto.Coaches, team, match.Coaches);
            if (coaches == null)
                return Result<MatchDto>.Failure(MatchCoachList.NotTeamMemberMessage);
        }

        var maps = ToMaps(dto.Maps);
        var (ourScore, opponentScore) = MatchScores.FromMaps(maps, dto.BestOf) ?? (dto.OurScore, dto.OpponentScore);

        var before = MatchBefore.Of(match);
        match.OpponentName = dto.OpponentName;
        match.Tournament = dto.Tournament;
        match.ScheduledDate = dto.ScheduledDate;
        match.PlayedDate = dto.Status == MatchStatus.Finished ? dto.PlayedDate : null;
        match.Status = dto.Status;
        match.Type = dto.Type;
        match.OurScore = ourScore;
        match.OpponentScore = opponentScore;
        match.BestOf = dto.BestOf;
        match.Notes = dto.Notes;

        var mapsBefore = match.Maps.ToList();
        match.Maps.Clear();
        foreach (var map in maps)
            match.Maps.Add(map);

        if (lineup != null)
        {
            match.Participations.Clear();
            foreach (var player in lineup)
                match.Participations.Add(player);
        }

        if (coaches != null)
        {
            match.Coaches.Clear();
            foreach (var coach in coaches)
                match.Coaches.Add(coach);
        }

        // Only a finished match keeps ratings and stats.
        if (match.Status != MatchStatus.Finished)
            foreach (var player in match.Participations)
                player.ClearStats();

        // A demo's stats belong to one map: they move along when the maps are reordered, and go when that map is
        // removed or renamed, or the match is no longer finished. The lineup totals stay as sent.
        var places = match.Status == MatchStatus.Finished ? PlaceDemos(match.DemoImports, mapsBefore, maps) : new();
        foreach (var import in match.DemoImports.ToList())
        {
            if (places.TryGetValue(import, out var order))
                import.MapOrder = order;
            else
                match.DemoImports.Remove(import);
        }

        var write = await _teamRepository.WriteAsManagerAsync(teamId, userId, async () =>
        {
            if (!await _matchRepository.UpdateAsync(match, dto.Version))
                return false;
            await _notifier.MatchSavedAsync(userId, before, match);
            return true;
        });
        if (!write.Done)
            return ManagerWriteResults.Failure<MatchDto>(write.Outcome, EditForbiddenMessage);
        if (!write.Value)
        {
            // Lost the race between loading and saving: tell a removed match and a newer edit apart.
            if (await _matchRepository.GetForEditAsync(teamId, matchId) == null)
                return Result<MatchDto>.NotFound("Match was not found. It may have just been removed.");
            return Result<MatchDto>.Conflict(EditConflictMessage);
        }

        var usernames = await _identityService.GetUsernamesByIdsAsync(UserIdsOf(match));
        return Result<MatchDto>.SuccessResult(MapToDto(match, usernames));
    }

    public async Task<Result<List<MatchDto>>> GetTeamMatchesAsync(string userId, int teamId, CancellationToken cancellationToken = default)
    {
        var team = await _teamRepository.GetByIdAsync(teamId, cancellationToken);
        if (team == null) return Result<List<MatchDto>>.NotFound("Team was not found.");

        if (!team.Members.Any(m => m.UserId == userId))
            return Result<List<MatchDto>>.Forbidden("You don't have access to the matches of this team.");

        var matches = await _matchRepository.GetMatchesByTeamIdAsync(teamId, cancellationToken);

        // One query for every name in every lineup.
        var usernames = await _identityService.GetUsernamesByIdsAsync(matches.SelectMany(UserIdsOf));
        var dtoList = matches.Select(m => MapToDto(m, usernames)).ToList();

        return Result<List<MatchDto>>.SuccessResult(dtoList);
    }

    public async Task<Result<TeamStatsDto>> GetTeamStatsAsync(string userId, int teamId, MatchKind? type, CancellationToken cancellationToken = default)
    {
        if (await _teamRepository.GetTeamMemberAsync(teamId, userId, cancellationToken) == null)
            return Result<TeamStatsDto>.Forbidden("You don't have access to the statistics of this team.");

        var maps = await _matchRepository.GetMapStatsAsync(teamId, type, cancellationToken);
        foreach (var map in maps)
            map.WinRatePercentage = Percentage(map.Wins, map.Played);

        var finished = (await _matchRepository.GetMatchesByTeamIdAsync(teamId, cancellationToken))
            .Where(m => m.Status == MatchStatus.Finished && (!type.HasValue || m.Type == type.Value))
            .OrderBy(m => m.PlayedDate ?? m.ScheduledDate)
            .ToList();

        var form = new List<FormPointDto>();
        int wins = 0;
        foreach (var match in finished)
        {
            if (match.Outcome == MatchOutcome.Win) wins++;
            form.Add(new FormPointDto
            {
                MatchId = match.Id,
                Date = match.PlayedDate ?? match.ScheduledDate,
                OpponentName = match.OpponentName,
                MatchOutcome = match.Outcome!.Value.ToString(),
                WinRatePercentage = Percentage(wins, form.Count + 1)
            });
        }

        var openings = await _matchRepository.GetOpeningCountsAsync(teamId, type, cancellationToken);
        var usernames = await _identityService.GetUsernamesByIdsAsync(openings.Players.Select(p => p.UserId));
        var roundLogs = await _matchRepository.GetRoundLogsAsync(teamId, type, cancellationToken);

        return Result<TeamStatsDto>.SuccessResult(new TeamStatsDto
        {
            MatchesPlayed = finished.Count,
            MapsPlayed = maps.Sum(m => m.Played),
            Maps = maps.OrderByDescending(m => m.Played).ThenBy(m => m.MapName).ToList(),
            Form = form,
            Openings = ToOpeningStats(openings, usernames),
            Rounds = RoundStats.From(roundLogs, openings.MapsWithoutRounds)
        });
    }

    private static OpeningStatsDto ToOpeningStats(OpeningCounts counts, IReadOnlyDictionary<string, string> usernames)
    {
        static OpeningSplitDto Split(IEnumerable<OpeningRoundCount> rows)
        {
            var list = rows.ToList();
            var advantage = list.Where(r => r.Opening == OpeningDuel.Won).ToList();
            var disadvantage = list.Where(r => r.Opening == OpeningDuel.Lost).ToList();
            var split = new OpeningSplitDto
            {
                AdvantageRounds = advantage.Sum(r => r.Rounds),
                AdvantageWins = advantage.Sum(r => r.Wins),
                DisadvantageRounds = disadvantage.Sum(r => r.Rounds),
                DisadvantageWins = disadvantage.Sum(r => r.Wins)
            };
            split.AdvantageWinRatePercentage = split.AdvantageRounds == 0 ? null : Percentage(split.AdvantageWins, split.AdvantageRounds);
            split.DisadvantageWinRatePercentage = split.DisadvantageRounds == 0 ? null : Percentage(split.DisadvantageWins, split.DisadvantageRounds);
            return split;
        }

        return new OpeningStatsDto
        {
            MapsWithRounds = counts.MapsWithRounds,
            MapsWithoutRounds = counts.MapsWithoutRounds,
            Overall = Split(counts.Rounds),
            T = Split(counts.Rounds.Where(r => !r.OurSideCt)),
            Ct = Split(counts.Rounds.Where(r => r.OurSideCt)),
            Maps = counts.Rounds
                .GroupBy(r => r.MapName)
                .Select(g => new MapOpeningStatsDto
                {
                    MapName = g.Key,
                    Overall = Split(g),
                    T = Split(g.Where(r => !r.OurSideCt)),
                    Ct = Split(g.Where(r => r.OurSideCt))
                })
                .OrderByDescending(m => m.Overall.AdvantageRounds + m.Overall.DisadvantageRounds)
                .ThenBy(m => m.MapName)
                .ToList(),
            Players = counts.Players
                .Select(p => new PlayerOpeningStatsDto
                {
                    UserId = p.UserId,
                    Username = usernames.GetValueOrDefault(p.UserId) ?? "Unknown",
                    Rounds = p.Rounds,
                    OpeningKills = p.OpeningKills,
                    FirstDeaths = p.FirstDeaths,
                    OpeningSuccessPercentage = p.OpeningKills + p.FirstDeaths == 0 ? null : Percentage(p.OpeningKills, p.OpeningKills + p.FirstDeaths)
                })
                .OrderByDescending(p => p.Rounds)
                .ThenBy(p => p.Username, StringComparer.OrdinalIgnoreCase)
                .ToList()
        };
    }

    // The new place of each demo's map. A map played twice is told apart by its score, then by its old place.
    private static Dictionary<MatchDemoImport, int> PlaceDemos(IEnumerable<MatchDemoImport> imports, List<MatchMap> before, List<MatchMap> after)
    {
        var places = new Dictionary<MatchDemoImport, int>();
        var waiting = imports.OrderBy(i => i.MapOrder).ToList();
        var free = after.OrderBy(m => m.Order).ToList();

        void Place(Func<MatchDemoImport, MatchMap, bool> fits)
        {
            foreach (var import in waiting.ToList())
            {
                var map = free.FirstOrDefault(m => string.Equals(m.MapName, import.MapName, StringComparison.OrdinalIgnoreCase) && fits(import, m));
                if (map == null)
                    continue;
                places[import] = map.Order;
                free.Remove(map);
                waiting.Remove(import);
            }
        }

        bool SameScore(MatchDemoImport import, MatchMap map) =>
            before.Any(b => b.Order == import.MapOrder && b.OurScore == map.OurScore && b.OpponentScore == map.OpponentScore);

        Place((import, map) => import.MapOrder == map.Order && SameScore(import, map));
        Place(SameScore);
        Place((import, map) => import.MapOrder == map.Order);
        Place((_, _) => true);
        return places;
    }

    public async Task<Result<List<MatchLineupEntryDto>>> SetLineupAsync(string userId, int teamId, int matchId, SetMatchLineupDto dto)
    {
        var team = await _teamRepository.GetByIdAsync(teamId);
        if (team == null)
            return Result<List<MatchLineupEntryDto>>.NotFound("Team was not found.");

        var requester = team.Members.FirstOrDefault(m => m.UserId == userId);
        if (requester == null || !requester.CanManageTeam)
            return Result<List<MatchLineupEntryDto>>.Forbidden(LineupForbiddenMessage);

        var players = dto.Players ?? new List<LineupPlayerDto>();
        if (players.Select(p => p.UserId).Distinct().Count() != players.Count)
            return Result<List<MatchLineupEntryDto>>.Failure("A player can only be in the lineup once.");

        var lineup = ToParticipations(players);

        // The requester's rights, the match and the players' membership are all checked in the same transaction as the write.
        var requireFinished = lineup.Any(p => p.HasStats);
        var write = await _teamRepository.WriteAsManagerAsync(teamId, userId, async () =>
        {
            // Read first, to tell who is new in the lineup.
            var match = await _matchRepository.GetWithLineupAsync(teamId, matchId);
            var outcome = await _matchRepository.ReplaceLineupAsync(teamId, matchId, lineup, requireFinished);
            if (outcome == LineupWriteOutcome.Done && match != null)
            {
                var before = MatchBefore.Of(match);
                match.Participations = lineup;
                await _notifier.MatchSavedAsync(userId, before, match);
            }
            return outcome;
        });
        if (!write.Done)
            return ManagerWriteResults.Failure<List<MatchLineupEntryDto>>(write.Outcome, LineupForbiddenMessage);

        switch (write.Value)
        {
            case LineupWriteOutcome.MatchNotFound:
                return Result<List<MatchLineupEntryDto>>.NotFound("Match was not found.");
            case LineupWriteOutcome.MatchNotFinished:
                return Result<List<MatchLineupEntryDto>>.Failure("Ratings and stats can only be added to a finished match.");
            case LineupWriteOutcome.NotTeamMembers:
                return Result<List<MatchLineupEntryDto>>.Failure("Every player in the lineup must be a member of the team.");
            case LineupWriteOutcome.CoachInLineup:
                return Result<List<MatchLineupEntryDto>>.Failure(CoachInLineupMessage);
            case LineupWriteOutcome.Conflict:
                return Result<List<MatchLineupEntryDto>>.Conflict("Someone else changed this lineup at the same time. Refresh and try again.");
        }

        var usernames = await _identityService.GetUsernamesByIdsAsync(lineup.Select(p => p.UserId));
        return Result<List<MatchLineupEntryDto>>.SuccessResult(ToLineupDto(lineup, usernames));
    }

    private static List<MatchMap> ToMaps(List<MatchMapDto>? maps) =>
        (maps ?? new List<MatchMapDto>())
            .Select((map, index) => new MatchMap
            {
                Order = index + 1,
                MapName = map.MapName.Trim(),
                OurScore = map.OurScore,
                OpponentScore = map.OpponentScore,
                OurFirstHalf = map.OurFirstHalf,
                OpponentFirstHalf = map.OpponentFirstHalf,
                OurSecondHalf = map.OurSecondHalf,
                OpponentSecondHalf = map.OpponentSecondHalf
            })
            .ToList();

    private static List<MatchParticipation> ToParticipations(IEnumerable<LineupPlayerDto> players) =>
        players
            .Select(p => new MatchParticipation
            {
                UserId = p.UserId,
                Role = string.IsNullOrWhiteSpace(p.Role) ? null : p.Role.Trim(),
                Played = p.Played,
                // Substitutes have no stats.
                Rating = p.Played ? p.Rating : null,
                Kills = p.Played ? p.Kills : null,
                Deaths = p.Played ? p.Deaths : null,
                Assists = p.Played ? p.Assists : null,
                Adr = p.Played ? p.Adr : null,
                HeadshotPercentage = p.Played ? p.HeadshotPercentage : null
            })
            .ToList();

    private static List<MatchLineupEntryDto> ToLineupDto(IEnumerable<MatchParticipation> lineup, IReadOnlyDictionary<string, string> usernames) =>
        lineup
            .OrderByDescending(p => p.Played)
            .ThenBy(p => p.Id)
            .Select(p => new MatchLineupEntryDto
            {
                UserId = p.UserId,
                Username = usernames.GetValueOrDefault(p.UserId) ?? "Unknown",
                Role = p.Role,
                Played = p.Played,
                Rating = p.Rating,
                Kills = p.Kills,
                Deaths = p.Deaths,
                Assists = p.Assists,
                Adr = p.Adr,
                HeadshotPercentage = p.HeadshotPercentage
            })
            .ToList();

    private static int Percentage(int part, int total) =>
        total == 0 ? 0 : (int)Math.Round((double)part / total * 100);

    // Everyone whose name a match shows: its lineup and the coaches from the team.
    internal static IEnumerable<string> UserIdsOf(Match match) =>
        match.Participations.Select(p => p.UserId)
            .Concat(match.Coaches.Where(c => c.UserId != null).Select(c => c.UserId!));

    internal static MatchDto MapToDto(Match match, IReadOnlyDictionary<string, string> usernames)
    {
        return new MatchDto
        {
            Id = match.Id,
            OpponentName = match.OpponentName,
            OpponentId = match.OpponentId,
            Tournament = match.Tournament,
            ScheduledDate = match.ScheduledDate,
            PlayedDate = match.PlayedDate,
            Status = match.Status.ToString(), // turns enum into string for easier display in the UI
            Type = match.Type.ToString(),
            FinalScore = match.FinalScore,
            BestOf = match.BestOf,
            Maps = match.Maps
                .OrderBy(m => m.Order)
                .Select(m => new MatchMapDto
                {
                    MapName = m.MapName,
                    OurScore = m.OurScore,
                    OpponentScore = m.OpponentScore,
                    OurFirstHalf = m.OurFirstHalf,
                    OpponentFirstHalf = m.OpponentFirstHalf,
                    OurSecondHalf = m.OurSecondHalf,
                    OpponentSecondHalf = m.OpponentSecondHalf
                })
                .ToList(),
            MatchOutcome = match.Outcome?.ToString(),
            Notes = match.Notes,
            Lineup = ToLineupDto(match.Participations, usernames),
            Coaches = MatchCoachList.ToDto(match.Coaches, usernames),
            ImportedMapOrders = match.DemoImports.Select(i => i.MapOrder).OrderBy(o => o).ToList(),
            Version = match.Version
        };
    }
}
