using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Application.Validators;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;

namespace RosterSensei.Application.Services;

// Saves the stats the browser read from a map's demo onto a match. The demo file never reaches the
// server: the browser reads it and sends only the scoreboard, so there is nothing large to stream,
// hold in memory or clean up here.
public class DemoImportService : IDemoImportService
{
    public const string PausedMessage =
        "Demo import is paused for now, most likely after a CS2 update, and comes back once the demo reader is updated. You can still enter stats by hand.";

    private const string ImportForbiddenMessage = "Only the team Owner, Captain, Officers or Coaches can import demos.";

    private const string EditConflictMessage =
        "Someone else changed this match while you were importing. Open it again and import the demo once more.";

    private readonly IMatchRepository _matchRepository;
    private readonly ITeamRepository _teamRepository;
    private readonly IDemoImportRepository _demoImportRepository;
    private readonly IIdentityService _identityService;
    private readonly IDemoImportSwitch _switch;
    private readonly TimeProvider _time;
    private readonly ITeamNotifier _notifier;

    public DemoImportService(
        IMatchRepository matchRepository,
        ITeamRepository teamRepository,
        IDemoImportRepository demoImportRepository,
        IIdentityService identityService,
        IDemoImportSwitch importSwitch,
        TimeProvider time,
        ITeamNotifier notifier)
    {
        _matchRepository = matchRepository;
        _teamRepository = teamRepository;
        _demoImportRepository = demoImportRepository;
        _identityService = identityService;
        _switch = importSwitch;
        _time = time;
        _notifier = notifier;
    }

    // Only the server's own switch pauses imports. A demo the browser can't read just shows that
    // person an error: nothing was uploaded, so a failed read costs them a few seconds and nobody else anything.
    public Result<DemoImportStatusDto> GetStatus()
    {
        var paused = _switch.IsPaused;
        return Result<DemoImportStatusDto>.SuccessResult(new DemoImportStatusDto { Paused = paused, Message = paused ? PausedMessage : null });
    }

    public async Task<Result<DemoImportPreviewDto>> PreviewAsync(string userId, int teamId, int matchId, PreviewDemoImportDto dto)
    {
        var (team, match, error) = await LoadAsync<DemoImportPreviewDto>(userId, teamId, matchId);
        return error ?? await PreviewAsync(team!, match!, dto.Demo);
    }

    public async Task<Result<DemoImportPreviewDto>> PreviewNewAsync(string userId, int teamId, PreviewDemoImportDto dto)
    {
        var (team, error) = await LoadTeamAsync<DemoImportPreviewDto>(userId, teamId);
        return error ?? await PreviewAsync(team!, new Match { TeamId = teamId }, dto.Demo);
    }

    private async Task<Result<DemoImportPreviewDto>> PreviewAsync(Team team, Match match, DemoSummaryDto demo)
    {
        var duplicate = await DuplicateMessageAsync(team.Id, match, demo.Fingerprint, mapOrder: null);
        if (duplicate != null)
            return Result<DemoImportPreviewDto>.Failure(duplicate);

        var links = await LinkAsync(team, demo);
        var mapName = NormalizeMapName(demo.MapName);
        var mapOrder = SuggestMapOrder(match, mapName, demo.Fingerprint);

        var sides = demo.Sides.Select(side => new DemoSidePreviewDto
        {
            Score = side.Score,
            FirstHalf = side.FirstHalf,
            SecondHalf = side.SecondHalf,
            Players = side.Players.Select(p =>
            {
                links.TryGetValue(p.SteamId, out var link);
                var verified = link is { Verified: true };
                return new DemoPlayerPreviewDto
                {
                    SteamId = p.SteamId,
                    Name = p.Name,
                    UserId = verified ? link!.UserId : null,
                    Username = verified ? link!.Username : null,
                    SuggestedUserId = verified ? null : link?.UserId,
                    SuggestedUsername = verified ? null : link?.Username,
                    CanPlay = link?.CanPlay ?? true,
                    Kills = p.Kills,
                    Deaths = p.Deaths,
                    Assists = p.Assists,
                    Adr = Adr(p.Damage, demo.Rounds),
                    HeadshotPercentage = HeadshotPercentage(p.HeadshotKills, p.Kills)
                };
            }).ToList(),
            Coaches = side.Coaches.Select(c =>
            {
                links.TryGetValue(c.SteamId, out var link);
                var verified = link is { Verified: true };
                return new DemoCoachPreviewDto
                {
                    SteamId = c.SteamId,
                    Name = c.Name,
                    UserId = verified ? link!.UserId : null,
                    Username = verified ? link!.Username : null,
                    SuggestedUserId = verified ? null : link?.UserId,
                    SuggestedUsername = verified ? null : link?.Username
                };
            }).ToList()
        }).ToList();

        // Unverified links still count when guessing our side, since the side can be switched in the preview.
        var memberCounts = demo.Sides.Select(s => s.Players.Count(p => links.ContainsKey(p.SteamId))).ToList();
        int? ourSide = memberCounts.Max() == 0 ? null : memberCounts[0] >= memberCounts[1] ? 0 : 1;

        var coaches = ourSide.HasValue ? MergeCoaches(match.Coaches, demo.Sides[ourSide.Value].Coaches, links) : match.Coaches.ToList();
        var usernames = await _identityService.GetUsernamesByIdsAsync(coaches.Where(c => c.UserId != null).Select(c => c.UserId!));

        return Result<DemoImportPreviewDto>.SuccessResult(new DemoImportPreviewDto
        {
            OurSide = ourSide,
            MapOrder = mapOrder,
            ReplacesImport = match.DemoImports.Any(i => i.MapOrder == mapOrder),
            Sides = sides,
            Coaches = MatchCoachList.ToDto(coaches, usernames)
        });
    }

    public async Task<Result<MatchDto>> ApplyAsync(string userId, int teamId, int matchId, ApplyDemoImportDto dto)
    {
        var demo = dto.Demo;
        var (team, match, error) = await LoadAsync<MatchDto>(userId, teamId, matchId);
        if (error != null)
            return error;
        if (match!.Version != dto.Version)
            return Result<MatchDto>.Conflict(EditConflictMessage);

        var duplicate = await DuplicateMessageAsync(teamId, match, demo.Fingerprint, dto.MapOrder);
        if (duplicate != null)
            return Result<MatchDto>.Failure(duplicate);

        var links = await LinkAsync(team!, demo);

        List<MatchCoach>? coaches;
        if (dto.Coaches != null)
        {
            coaches = MatchCoachList.Build(dto.Coaches, team!, match.Coaches);
            if (coaches == null)
                return Result<MatchDto>.Failure(MatchCoachList.NotTeamMemberMessage);
        }
        else
        {
            coaches = MergeCoaches(match.Coaches, demo.Sides[dto.OurSide].Coaches, links)
                .Select(c => new MatchCoach { UserId = c.UserId, Name = c.Name, SteamId = c.SteamId })
                .ToList();
        }

        var before = MatchBefore.Of(match);
        var problem = FillMap(match, team!, links, demo, dto.OurSide, dto.MapOrder, dto.Players, userId);
        if (problem != null)
            return Result<MatchDto>.Failure(problem);
        SetCoaches(match, coaches);
        Finish(match);

        return await SaveEditAsync(userId, teamId, match, before, dto.Version, new[] { demo.Fingerprint });
    }

    // Adds a match with the stats of its demos, or fills a scheduled match that was waiting for its result.
    // Everything is saved together, so a problem with one demo never leaves half a match behind.
    public async Task<Result<MatchDto>> AddFromDemosAsync(string userId, int teamId, AddMatchFromDemosDto dto)
    {
        var (team, error) = await LoadTeamAsync<MatchDto>(userId, teamId);
        if (error != null)
            return error;

        Match match;
        if (dto.MatchId is { } matchId)
        {
            var waiting = await _matchRepository.GetForEditAsync(teamId, matchId);
            if (waiting == null)
                return Result<MatchDto>.NotFound("Match was not found.");
            if (waiting.Version != dto.Version)
                return Result<MatchDto>.Conflict(EditConflictMessage);
            if (waiting.Status != MatchStatus.Scheduled)
                return Result<MatchDto>.Failure("This match isn't waiting for a result. Open its details to import a demo.");
            match = waiting;
        }
        else
        {
            match = new Match
            {
                TeamId = teamId,
                OpponentName = dto.OpponentName,
                Tournament = dto.Tournament,
                ScheduledDate = dto.ScheduledDate,
                PlayedDate = dto.ScheduledDate,
                Type = dto.Type
            };
        }
        var before = dto.MatchId != null ? MatchBefore.Of(match) : null;
        match.BestOf = dto.BestOf;

        foreach (var map in dto.Maps)
        {
            var duplicate = await DuplicateMessageAsync(teamId, match, map.Demo.Fingerprint, mapOrder: null);
            if (duplicate != null)
                return Result<MatchDto>.Failure(duplicate);
        }

        // The demos say what was played, in this order. Maps that were only planned follow, as far as they fit.
        var planned = match.Maps.OrderBy(m => m.Order).Select(m => m.MapName).ToList();
        match.Maps.Clear();
        var coaches = match.Coaches.ToList();
        for (var i = 0; i < dto.Maps.Count; i++)
        {
            var (demo, ourSide, players) = (dto.Maps[i].Demo, dto.Maps[i].OurSide, dto.Maps[i].Players);
            var links = await LinkAsync(team!, demo);
            coaches = MergeCoaches(coaches, demo.Sides[ourSide].Coaches, links);
            var problem = FillMap(match, team!, links, demo, ourSide, i + 1, players, userId);
            if (problem != null)
                return Result<MatchDto>.Failure(dto.Maps.Count == 1 ? problem : $"Map {i + 1}, {NormalizeMapName(demo.MapName)}: {problem}");
        }
        // A scheduled match can list the players who were expected. Those in none of the demos didn't play.
        var played = match.DemoImports.SelectMany(i => i.Players).Select(p => p.UserId).ToHashSet();
        foreach (var expected in match.Participations.Where(p => !played.Contains(p.UserId)))
            expected.Played = false;

        foreach (var name in planned)
            if (match.Maps.Count < dto.BestOf && !match.Maps.Any(m => string.Equals(m.MapName, name, StringComparison.OrdinalIgnoreCase)))
                match.Maps.Add(new MatchMap { Order = match.Maps.Count + 1, MapName = name });

        if (dto.Coaches != null)
        {
            var chosen = MatchCoachList.Build(dto.Coaches, team!, match.Coaches);
            if (chosen == null)
                return Result<MatchDto>.Failure(MatchCoachList.NotTeamMemberMessage);
            coaches = chosen;
        }
        SetCoaches(match, coaches.Select(c => new MatchCoach { UserId = c.UserId, Name = c.Name, SteamId = c.SteamId }).ToList());
        Finish(match);

        var fingerprints = dto.Maps.Select(m => m.Demo.Fingerprint).ToList();
        if (dto.MatchId != null)
            return await SaveEditAsync(userId, teamId, match, before, dto.Version, fingerprints);

        // Counted inside the manager write, like adding a match by hand.
        var write = await _teamRepository.WriteAsManagerAsync(teamId, userId, async () =>
        {
            if (await _matchRepository.CountAsync(teamId) >= TeamLimits.MaxMatches)
                return AddOutcome.Full;
            if (!await _matchRepository.TryAddAsync(match))
                return AddOutcome.Refused;
            await _notifier.MatchSavedAsync(userId, null, match);
            return AddOutcome.Added;
        });
        if (!write.Done)
            return ManagerWriteResults.Failure<MatchDto>(write.Outcome, ImportForbiddenMessage);
        if (write.Value == AddOutcome.Full)
            return Result<MatchDto>.Failure(TeamLimits.MatchesFull);
        if (write.Value == AddOutcome.Refused)
            return await DuplicateAfterRaceAsync(teamId, match, fingerprints)
                ?? Result<MatchDto>.Conflict("The match couldn't be saved because someone changed the team at the same time. Try again.");

        return await SavedAsync(match);
    }

    private enum AddOutcome { Added, Full, Refused }

    private async Task<Result<MatchDto>> SaveEditAsync(string userId, int teamId, Match match, MatchBefore? before, int version, IReadOnlyCollection<string> fingerprints)
    {
        var write = await _teamRepository.WriteAsManagerAsync(teamId, userId, async () =>
        {
            if (!await _matchRepository.UpdateAsync(match, version))
                return false;
            await _notifier.MatchSavedAsync(userId, before, match);
            return true;
        });
        if (!write.Done)
            return ManagerWriteResults.Failure<MatchDto>(write.Outcome, ImportForbiddenMessage);
        if (!write.Value)
        {
            // Lost a race: the match was removed, edited, or the same demo was imported at the same time.
            if (await _matchRepository.GetForEditAsync(teamId, match.Id) == null)
                return Result<MatchDto>.NotFound("Match was not found. It may have just been removed.");
            return await DuplicateAfterRaceAsync(teamId, match, fingerprints) ?? Result<MatchDto>.Conflict(EditConflictMessage);
        }
        return await SavedAsync(match);
    }

    private async Task<Result<MatchDto>?> DuplicateAfterRaceAsync(int teamId, Match match, IEnumerable<string> fingerprints)
    {
        foreach (var fingerprint in fingerprints)
            if (await DuplicateMessageAsync(teamId, match, fingerprint, mapOrder: null, ignoreLoaded: true) is { } message)
                return Result<MatchDto>.Failure(message);
        return null;
    }

    private async Task<Result<MatchDto>> SavedAsync(Match match)
    {
        var usernames = await _identityService.GetUsernamesByIdsAsync(MatchService.UserIdsOf(match));
        return Result<MatchDto>.SuccessResult(MatchService.MapToDto(match, usernames));
    }

    // Puts one demo onto a map of the match: its score, our players' stats and the round log. Returns what's
    // wrong when it can't. The match is only changed in memory.
    private string? FillMap(Match match, Team team, IReadOnlyDictionary<string, Link> links, DemoSummaryDto demo,
        int ourSide, int mapOrder, List<DemoPlayerLinkDto>? chosenPlayers, string userId)
    {
        // Which map of the match this demo fills.
        var mapName = NormalizeMapName(demo.MapName);
        var maxMaps = MaxMaps(match);
        if (mapOrder > Math.Min(match.Maps.Count + 1, maxMaps))
            return match.Maps.Count >= maxMaps
                ? $"This match has no map {mapOrder}. Pick one of its {match.Maps.Count} maps."
                : $"Maps are filled in order: this demo can be map {match.Maps.Count + 1} at most.";
        var map = match.Maps.FirstOrDefault(m => m.Order == mapOrder);
        if (map != null && !string.IsNullOrWhiteSpace(map.MapName) && !string.Equals(map.MapName, mapName, StringComparison.OrdinalIgnoreCase))
            return $"Map {mapOrder} of this match is {map.MapName}, but the demo was played on {mapName}.";

        var ours = demo.Sides[ourSide];
        var theirs = demo.Sides[1 - ourSide];
        var mapScore = new MatchMapDto
        {
            MapName = mapName,
            OurScore = ours.Score,
            OpponentScore = theirs.Score,
            OurFirstHalf = ours.FirstHalf,
            OpponentFirstHalf = theirs.FirstHalf,
            OurSecondHalf = ours.SecondHalf,
            OpponentSecondHalf = theirs.SecondHalf
        };
        var mapCheck = new MatchMapDtoValidator().Validate(mapScore);
        if (!mapCheck.IsValid)
            return mapCheck.Errors[0].ErrorMessage;

        // Who each of our players is.
        var players = new List<(DemoPlayerDto Player, string UserId)>();
        if (chosenPlayers == null)
        {
            foreach (var player in ours.Players)
                if (links.TryGetValue(player.SteamId, out var link) && link.Verified && link.CanPlay)
                    players.Add((player, link.UserId));
        }
        else
        {
            var inLineup = match.Participations.Select(p => p.UserId).ToHashSet();
            foreach (var chosen in chosenPlayers.Where(l => !string.IsNullOrWhiteSpace(l.UserId)))
            {
                var player = ours.Players.FirstOrDefault(p => p.SteamId == chosen.SteamId);
                if (player == null)
                    return "Only players from our side of the demo can be linked.";

                var member = team.Members.FirstOrDefault(m => m.UserId == chosen.UserId);
                if (member == null && !inLineup.Contains(chosen.UserId!))
                    return "Every linked player must be a member of the team.";
                if (member != null && !member.Role.CanPlay() && !inLineup.Contains(chosen.UserId!))
                    return "Coaches can't be put in a lineup.";

                players.Add((player, chosen.UserId!));
            }
        }
        if (players.Count == 0)
            return "Nobody on our side of the demo is linked to a team member, so there are no stats to save.";

        // The map's score, from the demo.
        if (map == null)
        {
            map = new MatchMap { Order = mapOrder, MapName = mapName };
            match.Maps.Add(map);
        }
        map.MapName = mapName;
        map.OurScore = mapScore.OurScore;
        map.OpponentScore = mapScore.OpponentScore;
        map.OurFirstHalf = mapScore.OurFirstHalf;
        map.OpponentFirstHalf = mapScore.OpponentFirstHalf;
        map.OurSecondHalf = mapScore.OurSecondHalf;
        map.OpponentSecondHalf = mapScore.OpponentSecondHalf;

        // A new demo for a map replaces the one imported before.
        var affected = new HashSet<string>(players.Select(p => p.UserId));
        foreach (var old in match.DemoImports.Where(i => i.MapOrder == mapOrder).ToList())
        {
            affected.UnionWith(old.Players.Select(p => p.UserId));
            match.DemoImports.Remove(old);
        }

        match.DemoImports.Add(new MatchDemoImport
        {
            TeamId = team.Id,
            MapOrder = mapOrder,
            MapName = mapName,
            Fingerprint = demo.Fingerprint,
            PatchVersion = demo.PatchVersion,
            ParserVersion = demo.ParserVersion,
            Rounds = demo.Rounds,
            ImportedByUserId = userId,
            ImportedAt = _time.GetUtcNow().UtcDateTime,
            Players = players.Select(p => new DemoPlayerStats
            {
                UserId = p.UserId,
                SteamId = p.Player.SteamId,
                Kills = p.Player.Kills,
                Deaths = p.Player.Deaths,
                Assists = p.Player.Assists,
                Damage = p.Player.Damage,
                HeadshotKills = p.Player.HeadshotKills,
                OpeningKills = demo.RoundLog?.Count(r => r.OpeningKillSteamId == p.Player.SteamId),
                FirstDeaths = demo.RoundLog?.Count(r => r.FirstDeathSteamId == p.Player.SteamId)
            }).ToList(),
            RoundLog = RoundLogFor(demo.RoundLog, ourSide)
        });

        // Lineup totals are the sums over every imported map. They replace stats entered by hand;
        // a rating stays, since demos don't have one.
        foreach (var playerId in affected)
        {
            var rows = match.DemoImports
                .SelectMany(i => i.Players.Where(p => p.UserId == playerId).Select(p => (Stats: p, i.Rounds)))
                .ToList();
            var participation = match.Participations.FirstOrDefault(p => p.UserId == playerId);
            if (rows.Count == 0)
            {
                if (participation != null)
                {
                    var rating = participation.Rating;
                    participation.ClearStats();
                    participation.Rating = rating;
                }
                continue;
            }

            if (participation == null)
            {
                participation = new MatchParticipation { UserId = playerId };
                match.Participations.Add(participation);
            }
            int kills = rows.Sum(r => r.Stats.Kills);
            participation.Played = true;
            participation.Kills = Math.Min(kills, PlayerMatchStats.MaxCount);
            participation.Deaths = Math.Min(rows.Sum(r => r.Stats.Deaths), PlayerMatchStats.MaxCount);
            participation.Assists = Math.Min(rows.Sum(r => r.Stats.Assists), PlayerMatchStats.MaxCount);
            participation.Adr = Adr(rows.Sum(r => r.Stats.Damage), rows.Sum(r => r.Rounds));
            participation.HeadshotPercentage = HeadshotPercentage(rows.Sum(r => r.Stats.HeadshotKills), kills);
        }
        return null;
    }

    private static void SetCoaches(Match match, IEnumerable<MatchCoach> coaches)
    {
        match.Coaches.Clear();
        foreach (var coach in coaches)
            match.Coaches.Add(coach);
    }

    private static void Finish(Match match)
    {
        // A demo means the map was played.
        match.Status = MatchStatus.Finished;
        if (MatchScores.FromMaps(match.Maps, match.BestOf) is var (our, opponent))
        {
            match.OurScore = our;
            match.OpponentScore = opponent;
        }
    }

    // The demo's rounds as our team saw them.
    public static List<DemoRound> RoundLogFor(IEnumerable<DemoRoundDto>? log, int ourSide) =>
        log?.Select(r => new DemoRound
        {
            Number = r.Number,
            OurSideCt = r.CtSide == ourSide,
            Won = r.Winner == ourSide,
            Opening = r.FirstDeathSide == null ? OpeningDuel.None
                : r.FirstDeathSide == ourSide ? OpeningDuel.Lost
                : OpeningDuel.Won
        }).ToList() ?? new List<DemoRound>();

    private sealed record Link(string UserId, string Username, bool CanPlay, bool Verified);

    private async Task<(Team? Team, Result<T>? Error)> LoadTeamAsync<T>(string userId, int teamId)
    {
        var team = await _teamRepository.GetByIdAsync(teamId);
        if (team == null)
            return (null, Result<T>.NotFound("Team was not found."));
        if (team.Members.FirstOrDefault(m => m.UserId == userId) is not { CanManageTeam: true })
            return (null, Result<T>.Forbidden(ImportForbiddenMessage));
        if (_switch.IsPaused)
            return (null, Result<T>.Failure(PausedMessage));
        return (team, null);
    }

    private async Task<(Team? Team, Match? Match, Result<T>? Error)> LoadAsync<T>(string userId, int teamId, int matchId)
    {
        var (team, error) = await LoadTeamAsync<T>(userId, teamId);
        if (error != null)
            return (null, null, error);

        var match = await _matchRepository.GetForEditAsync(teamId, matchId);
        if (match == null)
            return (null, null, Result<T>.NotFound("Match was not found."));
        if (match.Status == MatchStatus.Cancelled)
            return (null, null, Result<T>.Failure("A cancelled match can't have a demo. Change its status first."));

        return (team, match, null);
    }

    // Demo players who are members of this team, by Steam ID. One query for all of them.
    // Unverified links are only used as suggestions.
    private async Task<Dictionary<string, Link>> LinkAsync(Team team, DemoSummaryDto demo)
    {
        var steamIds = demo.Sides.SelectMany(s => s.Players.Select(p => p.SteamId).Concat(s.Coaches.Select(c => c.SteamId)));
        var byUser = await _identityService.GetUserIdsBySteamIdsAsync(steamIds);
        var members = byUser
            .Select(pair => (SteamId: pair.Key, pair.Value.Verified, Member: team.Members.FirstOrDefault(m => m.UserId == pair.Value.UserId)))
            .Where(x => x.Member != null)
            .ToList();
        var usernames = await _identityService.GetUsernamesByIdsAsync(members.Select(x => x.Member!.UserId));
        return members.ToDictionary(
            x => x.SteamId,
            x => new Link(x.Member!.UserId, usernames.GetValueOrDefault(x.Member.UserId) ?? "Unknown", x.Member.Role.CanPlay(), x.Verified));
    }

    // The saved coaches plus our side's coaches from the demo, without listing anyone twice.
    private static List<MatchCoach> MergeCoaches(IEnumerable<MatchCoach> saved, IEnumerable<DemoCoachDto> fromDemo, IReadOnlyDictionary<string, Link> links)
    {
        var result = saved.Select(c => new MatchCoach { Id = c.Id, UserId = c.UserId, Name = c.Name, SteamId = c.SteamId }).ToList();
        foreach (var coach in fromDemo)
        {
            if (links.TryGetValue(coach.SteamId, out var link) && !link.Verified)
                link = null;
            if (result.Any(c => c.SteamId == coach.SteamId || (link != null && c.UserId == link.UserId)))
                continue;
            result.Add(new MatchCoach
            {
                UserId = link?.UserId,
                Name = string.IsNullOrWhiteSpace(coach.Name) ? null : coach.Name.Trim(),
                SteamId = coach.SteamId
            });
        }
        return result;
    }

    // A message when this team already imported the demo somewhere other than this map of this match.
    private async Task<string?> DuplicateMessageAsync(int teamId, Match match, string fingerprint, int? mapOrder, bool ignoreLoaded = false)
    {
        var found = await _demoImportRepository.FindImportAsync(teamId, fingerprint);
        if (found == null)
            return null;
        var (foundMatch, foundOrder, opponent) = found.Value;
        if (foundMatch == match.Id && (mapOrder == null || foundOrder == mapOrder) && !ignoreLoaded)
            return null;
        return foundMatch == match.Id
            ? $"This demo was already imported as map {foundOrder} of this match."
            : $"This demo was already imported for the match against {opponent}.";
    }

    private static int SuggestMapOrder(Match match, string mapName, string fingerprint)
    {
        var sameDemo = match.DemoImports.FirstOrDefault(i => i.Fingerprint == fingerprint);
        if (sameDemo != null)
            return sameDemo.MapOrder;

        var imported = match.DemoImports.Select(i => i.MapOrder).ToHashSet();
        var sameMap = match.Maps
            .OrderBy(m => m.Order)
            .FirstOrDefault(m => !imported.Contains(m.Order) && string.Equals(m.MapName, mapName, StringComparison.OrdinalIgnoreCase));
        if (sameMap != null)
            return sameMap.Order;

        var next = match.Maps.Count == 0 ? 1 : match.Maps.Max(m => m.Order) + 1;
        if (next <= MaxMaps(match))
            return next;

        // No room for another map: most likely a better demo of one that's already there.
        return match.Maps
            .OrderBy(m => m.Order)
            .FirstOrDefault(m => string.Equals(m.MapName, mapName, StringComparison.OrdinalIgnoreCase))?.Order ?? match.Maps.Max(m => m.Order);
    }

    private static int MaxMaps(Match match) => match.BestOf ?? Math.Max(1, match.Maps.Count);

    // "de_mirage" becomes "Mirage", as the map pool spells it. A map outside the pool keeps its name.
    public static string NormalizeMapName(string mapName)
    {
        var name = mapName.Trim();
        foreach (var prefix in new[] { "de_", "cs_", "ar_" })
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                name = name[prefix.Length..];
        return MapPool.Find(name) ?? (name.Length == 0 ? mapName.Trim() : char.ToUpperInvariant(name[0]) + name[1..]);
    }

    public static decimal Adr(int damage, int rounds) =>
        rounds == 0 ? 0m : Math.Min(Math.Round((decimal)damage / rounds, 1, MidpointRounding.AwayFromZero), PlayerMatchStats.MaxAdr);

    public static decimal HeadshotPercentage(int headshotKills, int kills) =>
        kills == 0 ? 0m : Math.Round(100m * headshotKills / kills, 1, MidpointRounding.AwayFromZero);
}
