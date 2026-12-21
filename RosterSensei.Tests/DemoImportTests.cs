using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Services;
using RosterSensei.Application.Validators;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using RosterSensei.Infrastructure.Repositories;
using RosterSensei.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace RosterSensei.Tests;

// Uses the scoreboard of a real scrim demo (Mirage, 17 - 7, all 24 rounds played, two coaches).
public class DemoImportTests : IDisposable
{
    private const string Parser = "demoparser2 0.42.3";
    private const string Fingerprint = "098cacfe224a39161c9af77c7c21b7009c9947c9c58a616771f015268d2a600f";

    private readonly TestDatabase _db = new();
    private readonly string _owner;
    private readonly string _maze;
    private readonly string _muciek;
    private readonly string _altekz;
    private readonly string _coach;
    private readonly string _player;
    private readonly string _outsider;
    private readonly int _teamId;

    public DemoImportTests()
    {
        _owner = _db.AddUser("owner");
        _maze = _db.AddUser("maze");
        _muciek = _db.AddUser("muciek");
        _altekz = _db.AddUser("altekz");
        _coach = _db.AddUser("kairi");
        _player = _db.AddUser("player");
        _outsider = _db.AddUser("outsider");
        _teamId = _db.AddTeam(_owner,
            (_maze, TeamRole.Player), (_muciek, TeamRole.Player), (_altekz, TeamRole.Officer),
            (_coach, TeamRole.Coach), (_player, TeamRole.Player));
        _db.SetSteamId(_maze, "76561198212412773");
        _db.SetSteamId(_muciek, "76561198259230534");
        _db.SetSteamId(_altekz, "76561198209342312");
        _db.SetSteamId(_coach, "76561197995658520");
        // On the other team in the demo, but not a member here.
        _db.SetSteamId(_outsider, "76561198339617378");
    }

    public void Dispose() => _db.Dispose();

    private static DemoPlayerDto P(string steamId, string name, int k, int d, int a, int dmg, int hs) =>
        new() { SteamId = steamId, Name = name, Kills = k, Deaths = d, Assists = a, Damage = dmg, HeadshotKills = hs };

    // The losing side comes first, as a demo can list them in either order.
    private static DemoSummaryDto Scrim(string fingerprint = Fingerprint, int? patch = 14175, string parser = Parser) => new()
    {
        ParserVersion = parser,
        PatchVersion = patch,
        Fingerprint = fingerprint,
        MapName = "de_mirage",
        Rounds = 24,
        Sides =
        {
            new DemoSideDto
            {
                Score = 7, FirstHalf = 4, SecondHalf = 3,
                Players = new()
                {
                    P("76561198339617378", "forkyz", 16, 19, 6, 2154, 13),
                    P("76561198102158293", "thragg", 16, 18, 3, 1430, 7),
                    P("76561198981293954", "30days", 12, 22, 5, 1438, 9),
                    P("76561199044291307", "nnnnnnnnn", 10, 18, 6, 1293, 3),
                    P("76561198860321247", "demente", 10, 19, 4, 913, 6)
                }
            },
            new DemoSideDto
            {
                Score = 17, FirstHalf = 8, SecondHalf = 9,
                Players = new()
                {
                    P("76561198212412773", "Maze", 23, 13, 11, 2588, 13),
                    P("76561198259230534", "Muciek", 20, 11, 8, 2228, 6),
                    P("76561198209342312", "Altekz", 20, 15, 1, 1678, 9),
                    P("76561198182462587", "szarkira", 16, 12, 7, 1808, 11),
                    P("76561198176422667", "helicopter", 16, 13, 5, 1586, 12)
                },
                Coaches = new()
                {
                    new DemoCoachDto { SteamId = "76561197995658520", Name = "COACH Kairi" },
                    new DemoCoachDto { SteamId = "76561197997387847", Name = "COACH MusambaN1" }
                }
            }
        }
    };

    private static DemoRoundDto R(int number, int winner, int ctSide, int? firstDeathSide, string? firstDeath, string? openingKill) =>
        new() { Number = number, Winner = winner, CtSide = ctSide, FirstDeathSide = firstDeathSide, FirstDeathSteamId = firstDeath, OpeningKillSteamId = openingKill };

    // The same scrim's rounds, as the demo reader read them. Our side (1) is CT in the first half.
    private static DemoSummaryDto ScrimWithRounds(string fingerprint = Fingerprint)
    {
        var demo = Scrim(fingerprint);
        demo.RoundLog = new()
        {
            R(1, 0, 1, 1, "76561198259230534", "76561198339617378"),
            R(2, 1, 1, 1, "76561198209342312", "76561198102158293"),
            R(3, 1, 1, 0, "76561198860321247", "76561198212412773"),
            R(4, 1, 1, 0, "76561199044291307", "76561198259230534"),
            R(5, 1, 1, 0, "76561198981293954", "76561198182462587"),
            R(6, 0, 1, 1, "76561198209342312", "76561198339617378"),
            R(7, 0, 1, 0, "76561198339617378", "76561198259230534"),
            R(8, 1, 1, 0, "76561198102158293", "76561198259230534"),
            R(9, 0, 1, 1, "76561198259230534", "76561199044291307"),
            R(10, 1, 1, 1, "76561198259230534", "76561198102158293"),
            R(11, 1, 1, 0, "76561198981293954", "76561198212412773"),
            R(12, 1, 1, 0, "76561198339617378", "76561198259230534"),
            R(13, 0, 0, 1, "76561198209342312", "76561198981293954"),
            R(14, 0, 0, 1, "76561198182462587", "76561198981293954"),
            R(15, 1, 0, 0, "76561198339617378", "76561198176422667"),
            R(16, 1, 0, 0, "76561198981293954", "76561198182462587"),
            R(17, 1, 0, 0, "76561198339617378", "76561198209342312"),
            R(18, 1, 0, 1, "76561198209342312", "76561199044291307"),
            R(19, 1, 0, 0, "76561198981293954", "76561198176422667"),
            R(20, 1, 0, 0, "76561198860321247", "76561198212412773"),
            R(21, 1, 0, 1, "76561198209342312", "76561198981293954"),
            R(22, 1, 0, 1, "76561198209342312", "76561198860321247"),
            R(23, 0, 0, 0, "76561199044291307", "76561198259230534"),
            R(24, 1, 0, 0, "76561198102158293", "76561198212412773"),
        };
        return demo;
    }

    private int AddMatch(MatchStatus status = MatchStatus.Scheduled, int? bestOf = 1, params string[] maps)
    {
        using var context = _db.CreateContext();
        var match = new Match
        {
            TeamId = _teamId, OpponentName = "Friends", ScheduledDate = DateTime.UtcNow, Status = status, Type = MatchKind.Scrim, BestOf = bestOf,
            Maps = maps.Select((m, i) => new MatchMap { Order = i + 1, MapName = m }).ToList()
        };
        context.Matches.Add(match);
        context.SaveChanges();
        return match.Id;
    }

    private async Task<MatchDto> Match(int matchId) =>
        (await _db.MatchService().GetTeamMatchesAsync(_owner, _teamId)).Data!.Single(m => m.Id == matchId);

    private async Task<MatchDto> Import(int matchId, DemoSummaryDto? demo = null, int mapOrder = 1, string? asUser = null)
    {
        var version = (await Match(matchId)).Version;
        var result = await _db.DemoImportService().ApplyAsync(asUser ?? _owner, _teamId, matchId,
            new ApplyDemoImportDto { Demo = demo ?? Scrim(), OurSide = 1, MapOrder = mapOrder, Version = version });
        Assert.True(result.Success, result.ErrorMessage);
        return result.Data!;
    }

    [Fact]
    public async Task Preview_finds_our_side_and_links_players_and_coaches_by_Steam_account()
    {
        var matchId = AddMatch(maps: "Mirage");

        var result = await _db.DemoImportService().PreviewAsync(_owner, _teamId, matchId, new PreviewDemoImportDto { Demo = Scrim() });

        Assert.True(result.Success, result.ErrorMessage);
        var preview = result.Data!;
        Assert.Equal(1, preview.OurSide);
        Assert.Equal(1, preview.MapOrder);
        Assert.False(preview.ReplacesImport);

        var ours = preview.Sides[1];
        Assert.Equal(new[] { "maze", "muciek", "altekz", null, null }, ours.Players.Select(p => p.Username));
        var maze = ours.Players[0];
        Assert.Equal(107.8m, maze.Adr);
        Assert.Equal(56.5m, maze.HeadshotPercentage);

        // forkyz has a linked Steam account, but isn't on this team.
        Assert.All(preview.Sides[0].Players, p => Assert.Null(p.UserId));

        Assert.Equal(new[] { "kairi", "COACH MusambaN1" }, preview.Coaches.Select(c => c.DisplayName));
        Assert.Equal(_coach, preview.Coaches[0].UserId);
        Assert.Null(preview.Coaches[1].UserId);
    }

    [Fact]
    public async Task Preview_only_suggests_members_whose_Steam_link_is_unverified()
    {
        _db.SetSteamId(_muciek, "76561198259230534", verified: false);
        _db.SetSteamId(_coach, "76561197995658520", verified: false);
        var matchId = AddMatch(maps: "Mirage");

        var preview = (await _db.DemoImportService().PreviewAsync(_owner, _teamId, matchId, new PreviewDemoImportDto { Demo = Scrim() })).Data!;

        Assert.Equal(1, preview.OurSide);
        var muciek = preview.Sides[1].Players[1];
        Assert.Null(muciek.UserId);
        Assert.Null(muciek.Username);
        Assert.Equal(_muciek, muciek.SuggestedUserId);
        Assert.Equal("muciek", muciek.SuggestedUsername);
        var maze = preview.Sides[1].Players[0];
        Assert.Equal(_maze, maze.UserId);
        Assert.Null(maze.SuggestedUserId);

        var kairi = preview.Sides[1].Coaches[0];
        Assert.Null(kairi.UserId);
        Assert.Equal(_coach, kairi.SuggestedUserId);
        Assert.Null(preview.Coaches[0].UserId);
        Assert.Equal("COACH Kairi", preview.Coaches[0].DisplayName);
    }

    [Fact]
    public async Task Import_without_picks_leaves_out_players_whose_Steam_link_is_unverified()
    {
        _db.SetSteamId(_muciek, "76561198259230534", verified: false);
        var matchId = AddMatch(maps: "Mirage");

        var match = await Import(matchId);

        Assert.Equal(new[] { _maze, _altekz }.OrderBy(x => x), match.Lineup.Select(p => p.UserId).OrderBy(x => x));
    }

    [Fact]
    public async Task Import_links_an_unverified_player_once_the_importer_confirms_them()
    {
        _db.SetSteamId(_muciek, "76561198259230534", verified: false);
        var matchId = AddMatch(maps: "Mirage");
        var version = (await Match(matchId)).Version;

        var result = await _db.DemoImportService().ApplyAsync(_owner, _teamId, matchId, new ApplyDemoImportDto
        {
            Demo = Scrim(),
            OurSide = 1,
            MapOrder = 1,
            Version = version,
            Players = new()
            {
                new DemoPlayerLinkDto { SteamId = "76561198212412773", UserId = _maze },
                new DemoPlayerLinkDto { SteamId = "76561198259230534", UserId = _muciek }
            }
        });

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(92.8m, result.Data!.Lineup.Single(p => p.UserId == _muciek).Adr);
    }

    [Fact]
    public async Task Preview_has_no_side_when_nobody_from_the_team_is_in_the_demo()
    {
        var matchId = AddMatch();
        var demo = Scrim();
        demo.Sides[1].Players.RemoveRange(0, 3);

        var preview = (await _db.DemoImportService().PreviewAsync(_owner, _teamId, matchId, new PreviewDemoImportDto { Demo = demo })).Data!;

        Assert.Null(preview.OurSide);
    }

    [Fact]
    public async Task Import_saves_the_map_score_halves_lineup_stats_and_coaches()
    {
        var matchId = AddMatch(maps: "Mirage");

        var match = await Import(matchId);

        Assert.Equal("Finished", match.Status);
        Assert.Equal("17 - 7", match.FinalScore);
        var map = Assert.Single(match.Maps);
        Assert.Equal(("Mirage", 17, 7, 8, 4, 9, 3), (map.MapName, map.OurScore, map.OpponentScore, map.OurFirstHalf, map.OpponentFirstHalf, map.OurSecondHalf, map.OpponentSecondHalf));

        Assert.Equal(3, match.Lineup.Count);
        var maze = match.Lineup.Single(p => p.UserId == _maze);
        Assert.True(maze.Played);
        Assert.Equal((23, 13, 11, 107.8m, 56.5m), (maze.Kills!.Value, maze.Deaths!.Value, maze.Assists!.Value, maze.Adr!.Value, maze.HeadshotPercentage!.Value));
        var muciek = match.Lineup.Single(p => p.UserId == _muciek);
        Assert.Equal((92.8m, 30.0m), (muciek.Adr!.Value, muciek.HeadshotPercentage!.Value));

        Assert.Equal(new[] { "kairi", "COACH MusambaN1" }, match.Coaches.Select(c => c.DisplayName));
        Assert.Equal("76561197997387847", match.Coaches[1].SteamId);
        Assert.Equal(new[] { 1 }, match.ImportedMapOrders);
    }

    [Fact]
    public async Task Import_adds_the_map_when_the_match_has_none_yet()
    {
        var matchId = AddMatch();

        var match = await Import(matchId);

        Assert.Equal("Mirage", Assert.Single(match.Maps).MapName);
    }

    [Fact]
    public async Task Import_replaces_stats_entered_by_hand_but_keeps_the_rating()
    {
        var matchId = AddMatch(MatchStatus.Finished, maps: "Mirage");
        var set = await _db.MatchService().SetLineupAsync(_owner, _teamId, matchId, new SetMatchLineupDto
        {
            Players = new()
            {
                new LineupPlayerDto { UserId = _maze, Role = "AWPer", Rating = 1.45m, Kills = 1, Deaths = 1, Assists = 1, Adr = 1m, HeadshotPercentage = 1m },
                new LineupPlayerDto { UserId = _player, Played = false }
            }
        });
        Assert.True(set.Success, set.ErrorMessage);

        var match = await Import(matchId);

        var maze = match.Lineup.Single(p => p.UserId == _maze);
        Assert.Equal(("AWPer", 1.45m, 23), (maze.Role, maze.Rating!.Value, maze.Kills!.Value));
        // A substitute who isn't in the demo keeps their place.
        Assert.False(match.Lineup.Single(p => p.UserId == _player).Played);
    }

    [Fact]
    public async Task Importing_a_map_again_replaces_its_stats_instead_of_adding_them_up()
    {
        var matchId = AddMatch(maps: "Mirage");
        await Import(matchId);

        var corrected = Scrim(fingerprint: new string('a', 64));
        corrected.Sides[1].Players[0].Kills = 22;
        var match = await Import(matchId, corrected);

        Assert.Equal(22, match.Lineup.Single(p => p.UserId == _maze).Kills);
        Assert.Equal(new[] { 1 }, match.ImportedMapOrders);
    }

    [Fact]
    public async Task Stats_of_a_series_are_the_sums_over_its_imported_maps()
    {
        var matchId = AddMatch(bestOf: 3, maps: new[] { "Mirage", "Mirage" });
        await Import(matchId, mapOrder: 1);

        var second = Scrim(fingerprint: new string('b', 64));
        var match = await Import(matchId, second, mapOrder: 2);

        var maze = match.Lineup.Single(p => p.UserId == _maze);
        Assert.Equal((46, 26, 107.8m, 56.5m), (maze.Kills!.Value, maze.Deaths!.Value, maze.Adr!.Value, maze.HeadshotPercentage!.Value));
        // Two maps won.
        Assert.Equal("2 - 0", match.FinalScore);
        // Coaches are listed once.
        Assert.Equal(2, match.Coaches.Count);
    }

    [Fact]
    public async Task The_same_demo_cannot_be_imported_into_two_matches()
    {
        var first = AddMatch();
        var second = AddMatch();
        await Import(first);

        var version = (await Match(second)).Version;
        var result = await _db.DemoImportService().ApplyAsync(_owner, _teamId, second,
            new ApplyDemoImportDto { Demo = Scrim(), OurSide = 1, MapOrder = 1, Version = version });

        Assert.False(result.Success);
        Assert.Contains("already imported", result.ErrorMessage);
    }

    [Fact]
    public async Task Two_imports_of_the_same_demo_at_once_save_only_one()
    {
        var first = AddMatch();
        var second = AddMatch();

        // The second request loaded its match before the first one saved.
        await using var staleContext = _db.CreateContext();
        var repository = new MatchRepository(staleContext);
        var stale = (await repository.GetForEditAsync(_teamId, second))!;

        await Import(first);

        stale.DemoImports.Add(new MatchDemoImport { TeamId = _teamId, MapOrder = 1, MapName = "Mirage", Fingerprint = Fingerprint, ParserVersion = Parser, Rounds = 24, ImportedByUserId = _owner });
        Assert.False(await repository.UpdateAsync(stale, stale.Version));

        using var context = _db.CreateContext();
        Assert.Equal(1, await context.MatchDemoImports.CountAsync());
    }

    [Fact]
    public async Task A_demo_on_another_map_than_the_match_has_is_refused()
    {
        var matchId = AddMatch(maps: "Inferno");

        var result = await _db.DemoImportService().ApplyAsync(_owner, _teamId, matchId,
            new ApplyDemoImportDto { Demo = Scrim(), OurSide = 1, MapOrder = 1, Version = 0 });

        Assert.False(result.Success);
        Assert.Contains("Inferno", result.ErrorMessage);
    }

    [Fact]
    public async Task An_import_from_a_stale_match_version_is_refused()
    {
        var matchId = AddMatch();

        var result = await _db.DemoImportService().ApplyAsync(_owner, _teamId, matchId,
            new ApplyDemoImportDto { Demo = Scrim(), OurSide = 1, MapOrder = 1, Version = 5 });

        Assert.False(result.Success);
        Assert.Equal(Application.Common.ErrorType.Conflict, result.ErrorType);
    }

    [Fact]
    public async Task Only_team_managers_can_import()
    {
        var matchId = AddMatch();

        var asPlayer = await _db.DemoImportService().PreviewAsync(_player, _teamId, matchId, new PreviewDemoImportDto { Demo = Scrim() });
        var asOutsider = await _db.DemoImportService().PreviewAsync(_outsider, _teamId, matchId, new PreviewDemoImportDto { Demo = Scrim() });

        Assert.Equal(Application.Common.ErrorType.Forbidden, asPlayer.ErrorType);
        Assert.Equal(Application.Common.ErrorType.Forbidden, asOutsider.ErrorType);
        // A Coach can import.
        await Import(matchId, asUser: _coach);
    }

    [Fact]
    public async Task A_cancelled_match_cannot_get_a_demo()
    {
        var matchId = AddMatch(MatchStatus.Cancelled);

        var result = await _db.DemoImportService().PreviewAsync(_owner, _teamId, matchId, new PreviewDemoImportDto { Demo = Scrim() });

        Assert.False(result.Success);
    }

    [Fact]
    public async Task Players_can_be_linked_by_hand_and_left_out()
    {
        var matchId = AddMatch();
        var version = (await Match(matchId)).Version;

        var result = await _db.DemoImportService().ApplyAsync(_owner, _teamId, matchId, new ApplyDemoImportDto
        {
            Demo = Scrim(), OurSide = 1, MapOrder = 1, Version = version,
            Players = new()
            {
                new DemoPlayerLinkDto { SteamId = "76561198212412773", UserId = _maze },
                // szarkira hasn't linked Steam: picked by hand.
                new DemoPlayerLinkDto { SteamId = "76561198182462587", UserId = _player },
                new DemoPlayerLinkDto { SteamId = "76561198259230534", UserId = null }
            }
        });

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(16, result.Data!.Lineup.Single(p => p.UserId == _player).Kills);
        Assert.DoesNotContain(result.Data.Lineup, p => p.UserId == _muciek);
    }

    [Fact]
    public async Task A_player_from_the_other_side_or_a_Coach_cannot_be_linked()
    {
        var matchId = AddMatch();
        var service = _db.DemoImportService();

        var otherSide = await service.ApplyAsync(_owner, _teamId, matchId, new ApplyDemoImportDto
        {
            Demo = Scrim(), OurSide = 1, MapOrder = 1, Version = 0,
            Players = new() { new DemoPlayerLinkDto { SteamId = "76561198339617378", UserId = _player } }
        });
        var coach = await _db.DemoImportService().ApplyAsync(_owner, _teamId, matchId, new ApplyDemoImportDto
        {
            Demo = Scrim(), OurSide = 1, MapOrder = 1, Version = 0,
            Players = new() { new DemoPlayerLinkDto { SteamId = "76561198182462587", UserId = _coach } }
        });

        Assert.False(otherSide.Success);
        Assert.Equal("Coaches can't be put in a lineup.", coach.ErrorMessage);
    }

    [Fact]
    public async Task Coaches_can_be_set_by_hand_on_import()
    {
        var matchId = AddMatch();

        var result = await _db.DemoImportService().ApplyAsync(_owner, _teamId, matchId, new ApplyDemoImportDto
        {
            Demo = Scrim(), OurSide = 1, MapOrder = 1, Version = 0,
            Coaches = new() { new MatchCoachDto { Name = "Analyst Ana" } }
        });

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal("Analyst Ana", Assert.Single(result.Data!.Coaches).DisplayName);
    }

    private static UpdateMatchDto Edit(MatchDto match, params MatchMapDto[] maps) => new()
    {
        OpponentName = match.OpponentName, ScheduledDate = match.ScheduledDate, Status = MatchStatus.Finished, Type = MatchKind.Scrim,
        BestOf = 3, Maps = maps.ToList(), Version = match.Version
    };

    // Which map each demo of the match is on, by the demo's fingerprint.
    private Dictionary<string, int> DemoPlaces(int matchId)
    {
        using var context = _db.CreateContext();
        return context.MatchDemoImports.Where(i => i.MatchId == matchId).ToDictionary(i => i.Fingerprint, i => i.MapOrder);
    }

    [Fact]
    public async Task Reordering_maps_in_an_edit_moves_their_demos_along()
    {
        var matchId = AddMatch(bestOf: 3, maps: ["Mirage", "Nuke", "Inferno"]);
        var nuke = Scrim(new string('b', 64));
        nuke.MapName = "de_nuke";
        await Import(matchId);
        var imported = await Import(matchId, nuke, mapOrder: 2);

        // The two maps with a demo trade places.
        var edit = await _db.MatchService().UpdateMatchAsync(_owner, _teamId, matchId, Edit(imported,
            new MatchMapDto { MapName = "Nuke", OurScore = 17, OpponentScore = 7 }, new MatchMapDto { MapName = "Mirage", OurScore = 17, OpponentScore = 7 }, new MatchMapDto { MapName = "Inferno" }));

        Assert.True(edit.Success, edit.ErrorMessage);
        Assert.Equal([1, 2], edit.Data!.ImportedMapOrders);
        Assert.Equal(new() { [Fingerprint] = 2, [nuke.Fingerprint] = 1 }, DemoPlaces(matchId));
        using (var context = _db.CreateContext())
            Assert.Equal(imported.Version + 1, context.Matches.Single(m => m.Id == matchId).Version);

        // Nuke goes, and Mirage takes its place.
        edit = await _db.MatchService().UpdateMatchAsync(_owner, _teamId, matchId, Edit(edit.Data,
            new MatchMapDto { MapName = "Mirage", OurScore = 17, OpponentScore = 7 }, new MatchMapDto { MapName = "Inferno" }));

        Assert.True(edit.Success, edit.ErrorMessage);
        Assert.Equal(new() { [Fingerprint] = 1 }, DemoPlaces(matchId));
    }

    [Fact]
    public async Task Demos_of_a_map_played_twice_stay_with_their_own_score()
    {
        var matchId = AddMatch(bestOf: 3, maps: ["Mirage", "Mirage"]);
        var second = Scrim(new string('b', 64));
        second.Sides[0].Score = 6;
        second.Sides[0].SecondHalf = 2;
        second.Sides[1].Score = 18;
        second.Sides[1].SecondHalf = 10;
        await Import(matchId);
        var imported = await Import(matchId, second, mapOrder: 2);

        var edit = await _db.MatchService().UpdateMatchAsync(_owner, _teamId, matchId, Edit(imported,
            new MatchMapDto { MapName = "Mirage", OurScore = 18, OpponentScore = 6 }, new MatchMapDto { MapName = "Mirage", OurScore = 17, OpponentScore = 7 }));

        Assert.True(edit.Success, edit.ErrorMessage);
        Assert.Equal(new() { [Fingerprint] = 2, [second.Fingerprint] = 1 }, DemoPlaces(matchId));
    }

    [Fact]
    public async Task A_refused_edit_leaves_the_demos_where_they_were()
    {
        var matchId = AddMatch(bestOf: 3, maps: ["Mirage", "Nuke"]);
        var imported = await Import(matchId);
        using var context = _db.CreateContext();
        var repository = new MatchRepository(context);
        var match = (await repository.GetForEditAsync(_teamId, matchId))!;
        match.DemoImports.Single().MapOrder = 2;
        context.ChangeTracker.DetectChanges();

        Assert.False(await repository.UpdateAsync(match, imported.Version - 1));

        Assert.Equal(new() { [Fingerprint] = 1 }, DemoPlaces(matchId));
    }

    [Fact]
    public async Task Removing_an_imported_map_in_an_edit_drops_its_demo()
    {
        var matchId = AddMatch(maps: "Mirage");
        var imported = await Import(matchId);

        var edit = await _db.MatchService().UpdateMatchAsync(_owner, _teamId, matchId, new UpdateMatchDto
        {
            OpponentName = imported.OpponentName, ScheduledDate = imported.ScheduledDate, Status = MatchStatus.Finished, Type = MatchKind.Scrim,
            BestOf = 1, OurScore = 13, OpponentScore = 5, Maps = { new MatchMapDto { MapName = "Nuke", OurScore = 13, OpponentScore = 5 } },
            Version = imported.Version
        });

        Assert.True(edit.Success, edit.ErrorMessage);
        Assert.Empty(edit.Data!.ImportedMapOrders);
        // Coaches weren't sent, so they stay.
        Assert.Equal(2, edit.Data.Coaches.Count);
        using var context = _db.CreateContext();
        Assert.Equal(0, await context.Set<DemoPlayerStats>().CountAsync());
    }

    [Fact]
    public async Task Coaches_can_be_saved_with_a_match_and_must_be_members_or_named()
    {
        var service = _db.MatchService();
        var added = await service.AddMatchAsync(_owner, _teamId, new CreateMatchDto
        {
            OpponentName = "Friends", ScheduledDate = DateTime.UtcNow, Status = MatchStatus.Scheduled,
            Coaches = new() { new MatchCoachDto { UserId = _coach }, new MatchCoachDto { Name = "Guest coach" } }
        });
        var outsider = await _db.MatchService().AddMatchAsync(_owner, _teamId, new CreateMatchDto
        {
            OpponentName = "Friends", ScheduledDate = DateTime.UtcNow, Status = MatchStatus.Scheduled,
            Coaches = new() { new MatchCoachDto { UserId = _outsider } }
        });

        Assert.True(added.Success, added.ErrorMessage);
        Assert.Equal(new[] { "kairi", "Guest coach" }, added.Data!.Coaches.Select(c => c.DisplayName));
        Assert.False(outsider.Success);
    }

    [Fact]
    public async Task The_server_switch_pauses_import_for_every_team()
    {
        var matchId = AddMatch();
        Assert.False(_db.DemoImportService().GetStatus().Data!.Paused);

        _db.DemoImportSwitch.IsPaused = true;

        var status = _db.DemoImportService().GetStatus().Data!;
        Assert.True(status.Paused);
        Assert.Equal(DemoImportService.PausedMessage, status.Message);
        var preview = await _db.DemoImportService().PreviewAsync(_owner, _teamId, matchId, new PreviewDemoImportDto { Demo = Scrim() });
        Assert.Equal(DemoImportService.PausedMessage, preview.ErrorMessage);
        var apply = await _db.DemoImportService().ApplyAsync(_owner, _teamId, matchId,
            new ApplyDemoImportDto { Demo = Scrim(), MapOrder = 1, OurSide = 0, Version = 1 });
        Assert.Equal(DemoImportService.PausedMessage, apply.ErrorMessage);

        _db.DemoImportSwitch.IsPaused = false;

        Assert.True((await _db.DemoImportService().PreviewAsync(_owner, _teamId, matchId, new PreviewDemoImportDto { Demo = Scrim() })).Success);
    }

    [Theory]
    [InlineData("de_mirage", "Mirage")]
    [InlineData("de_dust2", "Dust2")]
    [InlineData("cs_office", "Office")]
    [InlineData("workshop_map", "Workshop_map")]
    public void Map_names_from_demos_are_spelled_like_the_map_pool(string demoName, string expected) =>
        Assert.Equal(expected, DemoImportService.NormalizeMapName(demoName));

    [Fact]
    public void The_real_scrim_passes_validation()
    {
        var result = new DemoSummaryDtoValidator().Validate(Scrim());
        Assert.True(result.IsValid, string.Join("; ", result.Errors));
        result = new DemoSummaryDtoValidator().Validate(ScrimWithRounds());
        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Fact]
    public void A_round_log_that_does_not_match_the_demo_is_refused()
    {
        var validator = new DemoSummaryDtoValidator();

        var missingRound = ScrimWithRounds(); missingRound.RoundLog!.RemoveAt(23);
        var outOfOrder = ScrimWithRounds(); outOfOrder.RoundLog![0].Number = 2;
        var wrongWinner = ScrimWithRounds(); wrongWinner.RoundLog![0].Winner = 1;
        var badSide = ScrimWithRounds(); badSide.RoundLog![0].CtSide = 2;
        // Muciek is on side 1, so he can't be side 0's first death or kill side 1's player.
        var victimOnOtherSide = ScrimWithRounds(); victimOnOtherSide.RoundLog![0].FirstDeathSide = 0;
        var killerOnSameSide = ScrimWithRounds(); killerOnSameSide.RoundLog![0].OpeningKillSteamId = "76561198212412773";
        var unknownPlayer = ScrimWithRounds(); unknownPlayer.RoundLog![0].OpeningKillSteamId = "76561190000000000";
        var nobodyDiedButNamed = ScrimWithRounds(); nobodyDiedButNamed.RoundLog![0].FirstDeathSide = null;

        foreach (var demo in new[] { missingRound, outOfOrder, wrongWinner, badSide, victimOnOtherSide, killerOnSameSide, unknownPlayer, nobodyDiedButNamed })
            Assert.False(validator.Validate(demo).IsValid);
    }

    [Fact]
    public async Task Import_saves_the_rounds_and_opening_duels_from_our_side()
    {
        var matchId = AddMatch(maps: "Mirage");
        await Import(matchId, ScrimWithRounds());

        using var context = _db.CreateContext();
        var import = await context.MatchDemoImports.Include(i => i.RoundLog).Include(i => i.Players).SingleAsync(i => i.MatchId == matchId);
        var rounds = import.RoundLog.OrderBy(r => r.Number).ToList();
        Assert.Equal(Enumerable.Range(1, 24), rounds.Select(r => r.Number));
        // Round 1: our CT side lost Muciek first and lost the round. Round 3: they lost a player first.
        Assert.Equal((true, false, OpeningDuel.Lost), (rounds[0].OurSideCt, rounds[0].Won, rounds[0].Opening));
        Assert.Equal((true, true, OpeningDuel.Won), (rounds[2].OurSideCt, rounds[2].Won, rounds[2].Opening));
        Assert.Equal((false, true, OpeningDuel.Won), (rounds[23].OurSideCt, rounds[23].Won, rounds[23].Opening));
        Assert.Equal(17, rounds.Count(r => r.Won));

        var players = import.Players.ToDictionary(p => p.UserId);
        Assert.Equal((4, 0), (players[_maze].OpeningKills, players[_maze].FirstDeaths));
        Assert.Equal((5, 3), (players[_muciek].OpeningKills, players[_muciek].FirstDeaths));
        Assert.Equal((1, 6), (players[_altekz].OpeningKills, players[_altekz].FirstDeaths));
    }

    [Fact]
    public async Task Team_stats_show_win_rates_after_the_first_kill_overall_per_side_map_and_player()
    {
        var matchId = AddMatch(maps: "Mirage");
        await Import(matchId, ScrimWithRounds());
        // Imported before round logs existed.
        var older = AddMatch(maps: "Mirage");
        await Import(older, Scrim(fingerprint: new string('c', 64)));

        var openings = (await _db.MatchService().GetTeamStatsAsync(_owner, _teamId, null)).AssertSuccess().Openings;

        Assert.Equal((1, 1), (openings.MapsWithRounds, openings.MapsWithoutRounds));
        static (int, int, int, int, int?, int?) Of(OpeningSplitDto s) =>
            (s.AdvantageRounds, s.AdvantageWins, s.DisadvantageRounds, s.DisadvantageWins, s.AdvantageWinRatePercentage, s.DisadvantageWinRatePercentage);
        Assert.Equal((14, 12, 10, 5, 86, 50), Of(openings.Overall));
        Assert.Equal((7, 6, 5, 2, 86, 40), Of(openings.Ct));
        Assert.Equal((7, 6, 5, 3, 86, 60), Of(openings.T));
        var mirage = Assert.Single(openings.Maps);
        Assert.Equal("Mirage", mirage.MapName);
        Assert.Equal(Of(openings.Ct), Of(mirage.Ct));

        var muciek = openings.Players.Single(p => p.UserId == _muciek);
        Assert.Equal(("muciek", 24, 5, 3, 62), (muciek.Username, muciek.Rounds, muciek.OpeningKills, muciek.FirstDeaths, muciek.OpeningSuccessPercentage));
        Assert.Equal(3, openings.Players.Count);

        // Only official matches: nothing.
        var official = (await _db.MatchService().GetTeamStatsAsync(_owner, _teamId, MatchKind.Official)).AssertSuccess().Openings;
        Assert.Equal((0, 0, 0), (official.MapsWithRounds, official.Overall.AdvantageRounds, official.Players.Count));
        Assert.Null(official.Overall.AdvantageWinRatePercentage);
    }

    [Fact]
    public async Task Team_stats_show_pistol_rounds_and_win_rates_per_half_and_side()
    {
        var matchId = AddMatch(maps: "Mirage");
        await Import(matchId, ScrimWithRounds());
        var older = AddMatch(maps: "Mirage");
        await Import(older, Scrim(fingerprint: new string('c', 64)));

        var rounds = (await _db.MatchService().GetTeamStatsAsync(_owner, _teamId, null)).AssertSuccess().Rounds;

        Assert.Equal((1, 1), (rounds.MapsWithRounds, rounds.MapsWithoutRounds));
        static (int, int, int?) Of(RoundRateDto r) => (r.Rounds, r.Wins, r.WinRatePercentage);
        // Lost both pistols (round 1 on CT, round 13 on T), then won round 2 and lost round 14.
        Assert.Equal((2, 0, 0), Of(rounds.Pistols.All.Pistols));
        Assert.Equal((0, 0, null), Of(rounds.Pistols.All.AfterWin));
        Assert.Equal((2, 1, 50), Of(rounds.Pistols.All.AfterLoss));
        Assert.Equal((1, 1, 100), Of(rounds.Pistols.Ct.AfterLoss));
        Assert.Equal((1, 0, 0), Of(rounds.Pistols.SecondHalf.AfterLoss));
        // 8 - 4 on CT, then 9 - 3 on T.
        Assert.Equal((12, 8, 67), Of(rounds.Halves.FirstHalf.Ct));
        Assert.Equal((0, 0, null), Of(rounds.Halves.FirstHalf.T));
        Assert.Equal((12, 9, 75), Of(rounds.Halves.SecondHalf.T));
        Assert.Equal((24, 17, 71), Of(rounds.Halves.All.Both));
        Assert.Equal("Mirage", Assert.Single(rounds.Maps).MapName);

        var official = (await _db.MatchService().GetTeamStatsAsync(_owner, _teamId, MatchKind.Official)).AssertSuccess().Rounds;
        Assert.Equal((0, 0, 0), (official.MapsWithRounds, official.Pistols.All.Pistols.Rounds, official.Maps.Count));
    }

    [Fact]
    public async Task Importing_a_map_again_replaces_its_round_log()
    {
        var matchId = AddMatch(maps: "Mirage");
        await Import(matchId, ScrimWithRounds());
        await Import(matchId, Scrim(fingerprint: new string('d', 64)));

        using var context = _db.CreateContext();
        Assert.Equal(0, await context.Set<DemoRound>().CountAsync());
        Assert.Null((await context.Set<DemoPlayerStats>().FirstAsync()).OpeningKills);
    }

    private static AddMatchFromDemosDto NewMatch(params DemoSummaryDto[] demos) => new()
    {
        OpponentName = "Friends", ScheduledDate = new DateTime(2026, 11, 20, 19, 0, 0, DateTimeKind.Utc), Type = MatchKind.Scrim,
        BestOf = demos.Length == 1 ? 1 : 3,
        Maps = demos.Select(d => new DemoMapDto { Demo = d, OurSide = 1 }).ToList()
    };

    private static DemoSummaryDto On(string map, char fingerprint)
    {
        var demo = Scrim(fingerprint: new string(fingerprint, 64));
        demo.MapName = map;
        return demo;
    }

    private int MatchCount()
    {
        using var context = _db.CreateContext();
        return context.Matches.Count();
    }

    [Fact]
    public async Task A_demo_can_be_previewed_before_its_match_exists()
    {
        var preview = (await _db.DemoImportService().PreviewNewAsync(_owner, _teamId, new PreviewDemoImportDto { Demo = Scrim() })).AssertSuccess();

        Assert.Equal(1, preview.OurSide);
        Assert.Equal("maze", preview.Sides[1].Players[0].Username);
        Assert.Equal(0, MatchCount());
    }

    [Fact]
    public async Task A_match_can_be_added_from_its_demo()
    {
        var match = (await _db.DemoImportService().AddFromDemosAsync(_owner, _teamId, NewMatch(Scrim()))).AssertSuccess();

        Assert.Equal(("Friends", "Finished", "Scrim", "17 - 7"), (match.OpponentName, match.Status, match.Type, match.FinalScore));
        Assert.Equal(match.ScheduledDate, match.PlayedDate);
        var saved = await Match(match.Id);
        Assert.Equal("Mirage", Assert.Single(saved.Maps).MapName);
        Assert.Equal(new[] { 1 }, saved.ImportedMapOrders);
        Assert.Equal(23, saved.Lineup.Single(p => p.UserId == _maze).Kills);
        Assert.Equal(new[] { "kairi", "COACH MusambaN1" }, saved.Coaches.Select(c => c.DisplayName));
    }

    [Fact]
    public async Task A_series_is_added_from_one_demo_per_map()
    {
        var lost = On("de_nuke", 'b');
        var dto = NewMatch(Scrim(), lost, On("de_inferno", 'c'));
        // On Nuke our team was the side that lost, with one player linked by hand.
        dto.Maps[1].OurSide = 0;
        dto.Maps[1].Players = new() { new DemoPlayerLinkDto { SteamId = "76561198102158293", UserId = _maze } };

        var match = (await _db.DemoImportService().AddFromDemosAsync(_owner, _teamId, dto)).AssertSuccess();

        Assert.Equal("2 - 1", match.FinalScore);
        Assert.Equal(new[] { "Mirage", "Nuke", "Inferno" }, match.Maps.Select(m => m.MapName));
        Assert.Equal(new[] { 1, 2, 3 }, match.ImportedMapOrders);
        Assert.Equal(23 + 16 + 23, match.Lineup.Single(p => p.UserId == _maze).Kills);
        Assert.Equal(2, match.Coaches.Count);
    }

    [Fact]
    public async Task A_problem_with_one_demo_saves_nothing()
    {
        var dto = NewMatch(Scrim(), On("de_nuke", 'b'));
        dto.Maps[1].Players = new();

        var result = await _db.DemoImportService().AddFromDemosAsync(_owner, _teamId, dto);

        Assert.False(result.Success);
        Assert.StartsWith("Map 2, Nuke: Nobody on our side", result.ErrorMessage);
        Assert.Equal(0, MatchCount());
    }

    [Fact]
    public async Task Demos_can_fill_a_match_that_was_waiting_for_its_result()
    {
        // Planned on other maps, with a player who didn't show up.
        var matchId = AddMatch(bestOf: null, maps: new[] { "Ancient", "Mirage", "Dust2" });
        using (var context = _db.CreateContext())
        {
            context.Matches.Single(m => m.Id == matchId).Participations.Add(new MatchParticipation { UserId = _player, Played = true });
            context.SaveChanges();
        }
        var dto = NewMatch(Scrim(), On("de_nuke", 'b'));
        (dto.MatchId, dto.Version, dto.OpponentName) = (matchId, (await Match(matchId)).Version, "");

        (await _db.DemoImportService().AddFromDemosAsync(_owner, _teamId, dto)).AssertSuccess();

        Assert.Equal(1, MatchCount());
        var saved = await Match(matchId);
        Assert.Equal(("Friends", "Finished", "2 - 0", 3), (saved.OpponentName, saved.Status, saved.FinalScore, saved.BestOf));
        Assert.Equal(new[] { "Mirage", "Nuke", "Ancient" }, saved.Maps.Select(m => m.MapName));
        Assert.Null(saved.Maps[2].OurScore);
        Assert.False(saved.Lineup.Single(p => p.UserId == _player).Played);
        Assert.True(saved.Lineup.Single(p => p.UserId == _maze).Played);
    }

    [Fact]
    public async Task A_waiting_match_that_changed_or_got_its_result_is_not_overwritten()
    {
        var waiting = AddMatch();
        var stale = NewMatch(Scrim());
        (stale.MatchId, stale.Version) = (waiting, 99);
        Assert.Equal(ErrorType.Conflict, (await _db.DemoImportService().AddFromDemosAsync(_owner, _teamId, stale)).ErrorType);

        var finished = NewMatch(Scrim());
        finished.MatchId = AddMatch(MatchStatus.Finished);
        var result = await _db.DemoImportService().AddFromDemosAsync(_owner, _teamId, finished);
        Assert.Contains("isn't waiting for a result", result.ErrorMessage);
    }

    [Fact]
    public async Task A_demo_already_imported_cannot_add_another_match()
    {
        (await _db.DemoImportService().AddFromDemosAsync(_owner, _teamId, NewMatch(Scrim()))).AssertSuccess();

        var again = await _db.DemoImportService().AddFromDemosAsync(_owner, _teamId, NewMatch(Scrim()));

        Assert.Equal("This demo was already imported for the match against Friends.", again.ErrorMessage);
        Assert.Equal(1, MatchCount());
    }

    [Fact]
    public async Task Two_matches_added_from_the_same_demo_at_once_save_only_one()
    {
        // The other request finishes between this one's check and its save.
        _db.BeforeNextManagerWrite = () =>
            _db.DemoImportService().AddFromDemosAsync(_owner, _teamId, NewMatch(Scrim())).GetAwaiter().GetResult().AssertSuccess();

        var late = await _db.DemoImportService().AddFromDemosAsync(_owner, _teamId, NewMatch(Scrim()));

        Assert.Equal("This demo was already imported for the match against Friends.", late.ErrorMessage);
        Assert.Equal(1, MatchCount());
    }

    [Fact]
    public async Task Only_team_managers_can_add_a_match_from_a_demo()
    {
        Assert.Equal(ErrorType.Forbidden, (await _db.DemoImportService().PreviewNewAsync(_player, _teamId, new PreviewDemoImportDto { Demo = Scrim() })).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await _db.DemoImportService().AddFromDemosAsync(_player, _teamId, NewMatch(Scrim()))).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await _db.DemoImportService().AddFromDemosAsync(_outsider, _teamId, NewMatch(Scrim()))).ErrorType);
    }

    [Fact]
    public void Broken_matches_from_demos_are_refused()
    {
        var validator = new AddMatchFromDemosDtoValidator();
        Assert.True(validator.Validate(NewMatch(Scrim())).IsValid);

        var noOpponent = NewMatch(Scrim()); noOpponent.OpponentName = "";
        var noDemo = NewMatch(); noDemo.BestOf = 1;
        var tooManyMaps = NewMatch(Scrim(), On("de_nuke", 'b')); tooManyMaps.BestOf = 1;
        var sameDemoTwice = NewMatch(Scrim(), Scrim());
        var badDemo = NewMatch(Scrim(fingerprint: "ABC"));
        var badFormat = NewMatch(Scrim()); badFormat.BestOf = 4;
        foreach (var dto in new[] { noOpponent, noDemo, tooManyMaps, sameDemoTwice, badDemo, badFormat })
            Assert.False(validator.Validate(dto).IsValid);

        // A scheduled match brings its own opponent and date.
        var waiting = NewMatch(Scrim()); (waiting.MatchId, waiting.OpponentName, waiting.ScheduledDate) = (5, "", default);
        Assert.True(validator.Validate(waiting).IsValid);
    }

    [Fact]
    public void Broken_demo_summaries_are_refused()
    {
        var validator = new DemoSummaryDtoValidator();

        var wrongRounds = Scrim(); wrongRounds.Rounds = 23;
        var badHalves = Scrim(); badHalves.Sides[0].FirstHalf = 5;
        var moreHeadshots = Scrim(); moreHeadshots.Sides[0].Players[0].HeadshotKills = 99;
        var badSteam = Scrim(); badSteam.Sides[0].Players[0].SteamId = "123";
        var badFingerprint = Scrim(fingerprint: "ABC");
        var twice = Scrim(); twice.Sides[0].Players[0].SteamId = twice.Sides[1].Players[0].SteamId;

        foreach (var demo in new[] { wrongRounds, badHalves, moreHeadshots, badSteam, badFingerprint, twice })
            Assert.False(validator.Validate(demo).IsValid);
    }

    [Theory]
    // A demo of the map that already has one replaces it when the series is full.
    [InlineData("Mirage", "de_mirage", 1, true)]
    // A demo of another map can't be added past the best-of either.
    [InlineData("Mirage", "de_nuke", 1, true)]
    public async Task The_suggested_map_stays_within_the_series(string imported, string demoMap, int order, bool replaces)
    {
        var matchId = AddMatch(maps: imported);
        await Import(matchId);

        var preview = (await _db.DemoImportService().PreviewAsync(_owner, _teamId, matchId, new PreviewDemoImportDto { Demo = On(demoMap, 'b') })).AssertSuccess();

        Assert.Equal((order, replaces), (preview.MapOrder, preview.ReplacesImport));
    }

    [Fact]
    public async Task A_full_series_suggests_the_map_the_demo_was_played_on()
    {
        var matchId = AddMatch(bestOf: 2, maps: new[] { "Nuke", "Mirage" });
        await Import(matchId, mapOrder: 2);

        var preview = (await _db.DemoImportService().PreviewAsync(_owner, _teamId, matchId, new PreviewDemoImportDto { Demo = On("de_mirage", 'b') })).AssertSuccess();

        Assert.Equal((2, true), (preview.MapOrder, preview.ReplacesImport));
        Assert.Equal(new[] { 2 }, (await Import(matchId, On("de_mirage", 'b'), preview.MapOrder)).ImportedMapOrders);
    }
}
