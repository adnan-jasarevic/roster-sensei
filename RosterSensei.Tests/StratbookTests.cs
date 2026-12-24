using Microsoft.EntityFrameworkCore;
using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Validators;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using RosterSensei.Tests.Infrastructure;

namespace RosterSensei.Tests;

// The stratbook: strats per map and side, the team's position names and round types, and notes.
public class StratbookTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly string _owner;
    private readonly string _coach;
    private readonly string _player;
    private readonly string _outsider;
    private readonly int _teamId;

    public StratbookTests()
    {
        _owner = _db.AddUser("owner");
        _coach = _db.AddUser("coach");
        _player = _db.AddUser("player");
        _outsider = _db.AddUser("outsider");
        _teamId = _db.AddTeam(_owner, (_coach, TeamRole.Coach), (_player, TeamRole.Player));
    }

    public void Dispose() => _db.Dispose();

    private static SaveStratDto Strat(string name = "A split", string map = "Mirage", string side = "T", string roundType = "Setround") => new()
    {
        MapName = map,
        Side = side,
        RoundType = roundType,
        Name = name,
        Positions = ["Palace", "Ramp", " ", "Smoke CT", "AWP from ramp"],
        Description = "Default into a late A split.",
        Link = "https://www.youtube.com/watch?v=abc",
        Status = "NotReady"
    };

    private async Task<int> AddAsync(SaveStratDto dto, string? userId = null)
    {
        var added = await _db.StratbookService().AddStratAsync(userId ?? _owner, _teamId, dto);
        Assert.True(added.Success, added.ErrorMessage);
        return added.Data;
    }

    private async Task<StratbookDto> GetAsync(string? userId = null) => (await _db.StratbookService().GetAsync(userId ?? _player, _teamId)).Data!;

    [Fact]
    public async Task A_new_stratbook_has_the_premade_round_types_and_default_positions()
    {
        var book = await GetAsync();

        Assert.Equal(MapPool.Maps, book.Maps);
        Assert.Equal(["Setround", "Forcebuy", "Pistol", "Antieco", "Setup"], book.RoundTypes.Select(t => t.Name));
        Assert.All(book.RoundTypes, t => Assert.False(t.Custom));
        Assert.Equal(["Entry", "Second", "Support", "Lurker", "AWP"], book.Sides["T"].Positions);
        Assert.Equal(["A anchor", "B anchor", "Rotator", "Support", "AWP"], book.Sides["CT"].Positions);
        Assert.Empty(book.Strats);
        Assert.Equal(_player, book.CurrentUserId);
    }

    [Fact]
    public async Task Managers_add_strats_that_every_member_reads()
    {
        await AddAsync(Strat("B rush", side: "T", roundType: "pistol"), _coach);
        await AddAsync(Strat("Stack A", side: "CT", roundType: "Antieco"));

        var book = await GetAsync();

        Assert.Equal(["B rush", "Stack A"], book.Strats.Select(s => s.Name));
        var rush = book.Strats[0];
        Assert.Equal(("Mirage", "T", "Pistol", "NotReady"), (rush.MapName, rush.Side, rush.RoundType, rush.Status));
        Assert.Equal(["Palace", "Ramp", null, "Smoke CT", "AWP from ramp"], rush.Positions);
        Assert.Equal("https://www.youtube.com/watch?v=abc", rush.Link);
        Assert.Equal(1, book.RoundTypes.Single(t => t.Name == "Pistol").StratCount);
    }

    [Fact]
    public async Task Players_and_outsiders_cannot_change_the_stratbook()
    {
        var id = await AddAsync(Strat());
        var service = _db.StratbookService();

        Assert.Equal(ErrorType.Forbidden, (await service.AddStratAsync(_player, _teamId, Strat())).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await service.UpdateStratAsync(_player, _teamId, id, Strat("Mine"))).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await service.DeleteStratAsync(_player, _teamId, id)).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await service.SavePositionsAsync(_player, _teamId, Names("T", "a", "b", "c", "d", "e"))).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await service.AddRoundTypeAsync(_player, _teamId, new() { Name = "Eco" })).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await service.GetAsync(_outsider, _teamId)).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await service.GetNotesAsync(_outsider, _teamId, id)).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await service.AddNoteAsync(_outsider, _teamId, id, new() { Text = "hi" })).ErrorType);
    }

    [Fact]
    public async Task A_manager_who_loses_the_role_mid_request_cannot_save()
    {
        _db.BeforeNextManagerWrite = () => _db.SetRole(_teamId, _coach, TeamRole.Player);

        var result = await _db.StratbookService().AddStratAsync(_coach, _teamId, Strat());

        Assert.Equal(ErrorType.Forbidden, result.ErrorType);
        Assert.Empty((await GetAsync()).Strats);
    }

    [Fact]
    public async Task An_edit_over_newer_changes_is_refused()
    {
        var id = await AddAsync(Strat());
        var version = (await GetAsync()).Strats.Single().Version;

        var first = Strat("Late A");
        first.Version = version;
        first.Status = "Ready";
        Assert.True((await _db.StratbookService().UpdateStratAsync(_coach, _teamId, id, first)).Success);

        var second = Strat("Fast A");
        second.Version = version;
        Assert.Equal(ErrorType.Conflict, (await _db.StratbookService().UpdateStratAsync(_owner, _teamId, id, second)).ErrorType);

        var saved = (await GetAsync()).Strats.Single();
        Assert.Equal(("Late A", "Ready"), (saved.Name, saved.Status));
    }

    [Fact]
    public async Task Strats_of_another_team_cannot_be_touched()
    {
        var otherOwner = _db.AddUser("other");
        var otherTeam = _db.AddTeam(otherOwner);
        var theirs = (await _db.StratbookService().AddStratAsync(otherOwner, otherTeam, Strat())).Data;
        var service = _db.StratbookService();

        var edit = Strat("Taken");
        Assert.Equal(ErrorType.NotFound, (await service.UpdateStratAsync(_owner, _teamId, theirs, edit)).ErrorType);
        Assert.Equal(ErrorType.NotFound, (await service.DeleteStratAsync(_owner, _teamId, theirs)).ErrorType);
        Assert.Equal(ErrorType.NotFound, (await service.GetNotesAsync(_player, _teamId, theirs)).ErrorType);
        Assert.Equal(ErrorType.NotFound, (await service.AddNoteAsync(_player, _teamId, theirs, new() { Text = "hi" })).ErrorType);
        Assert.Equal("A split", (await service.GetAsync(otherOwner, otherTeam)).Data!.Strats.Single().Name);
    }

    [Fact]
    public async Task Custom_round_types_can_be_added_used_and_removed_when_unused()
    {
        var service = _db.StratbookService();
        Assert.True((await service.AddRoundTypeAsync(_coach, _teamId, new() { Name = "Eco" })).Success);
        Assert.False((await service.AddRoundTypeAsync(_coach, _teamId, new() { Name = "eco" })).Success);
        Assert.False((await service.AddRoundTypeAsync(_coach, _teamId, new() { Name = "FORCEBUY" })).Success);

        var unknown = await service.AddStratAsync(_owner, _teamId, Strat(roundType: "Half buy"));
        Assert.False(unknown.Success);

        var id = await AddAsync(Strat(roundType: "ECO"));
        var book = await GetAsync();
        Assert.Equal("Eco", book.Strats.Single().RoundType);
        var eco = book.RoundTypes.Single(t => t.Custom);
        Assert.Equal(1, eco.StratCount);

        Assert.False((await service.DeleteRoundTypeAsync(_owner, _teamId, eco.Id!.Value)).Success);
        Assert.True((await service.DeleteStratAsync(_owner, _teamId, id)).Success);
        Assert.True((await service.DeleteRoundTypeAsync(_owner, _teamId, eco.Id!.Value)).Success);
        Assert.DoesNotContain((await GetAsync()).RoundTypes, t => t.Custom);
    }

    private static SaveStratPositionsDto Names(string side, params string[] names) => new()
    {
        Sides = new() { [side] = new() { Names = [.. names] } }
    };

    private static SaveStratSideDto Side(MapSide side, params string?[] playerIds) => new()
    {
        Names = [.. StratPositions.DefaultNames(side)],
        PlayerIds = [.. playerIds]
    };

    private static SaveStratPositionsDto Players(params string?[] ids) => new() { Sides = new() { ["T"] = Side(MapSide.T, ids) } };

    private async Task<IEnumerable<string?>> PlayerIdsAsync(string side, string? userId = null) =>
        (await GetAsync(userId)).Sides[side].Players.Select(p => p?.UserId);

    [Fact]
    public async Task Each_side_has_its_own_position_names_that_go_back_to_their_defaults()
    {
        var service = _db.StratbookService();
        Assert.True((await service.SavePositionsAsync(_coach, _teamId, Names("T", "Entry", " Rifler ", "Support", "Lurker", "Sniper"))).Success);
        Assert.True((await service.SavePositionsAsync(_coach, _teamId, Names("CT", "Connector", "B anchor", "Rotator", "Support", "AWP"))).Success);
        var sides = (await GetAsync()).Sides;
        Assert.Equal(["Entry", "Rifler", "Support", "Lurker", "Sniper"], sides["T"].Positions);
        Assert.Equal(["Connector", "B anchor", "Rotator", "Support", "AWP"], sides["CT"].Positions);

        var defaults = new SaveStratPositionsDto
        {
            Sides = new()
            {
                ["T"] = new() { Names = [.. StratPositions.DefaultNames(MapSide.T)] },
                ["CT"] = new() { Names = [.. StratPositions.DefaultNames(MapSide.CT)] }
            }
        };
        Assert.True((await service.SavePositionsAsync(_coach, _teamId, defaults)).Success);
        Assert.Equal(StratPositions.DefaultNames(MapSide.T), (await GetAsync()).Sides["T"].Positions);
        await using var context = _db.CreateContext();
        Assert.Empty(context.StratPositions);
    }

    [Fact]
    public async Task Managers_assign_players_to_positions_that_every_member_sees()
    {
        Assert.Equal(new string?[5], await PlayerIdsAsync("T"));

        var saved = await _db.StratbookService().SavePositionsAsync(_coach, _teamId, Players(_owner, null, _player, " ", null));
        Assert.True(saved.Success, saved.ErrorMessage);
        Assert.Equal(["owner", null, "player", null, null], (await GetAsync()).Sides["T"].Players.Select(p => p?.Username));
        Assert.Equal(new string?[5], await PlayerIdsAsync("CT"));

        // Players can swap positions in one save, and saving only names keeps them where they are.
        Assert.True((await _db.StratbookService().SavePositionsAsync(_owner, _teamId, Players(_player, null, _owner, null, null))).Success);
        Assert.True((await _db.StratbookService().SavePositionsAsync(_owner, _teamId, Names("T", "a", "b", "c", "d", "e"))).Success);
        Assert.Equal([_player, null, _owner, null, null], await PlayerIdsAsync("T"));
    }

    [Fact]
    public async Task A_player_can_have_a_different_position_on_each_side()
    {
        var saved = await _db.StratbookService().SavePositionsAsync(_owner, _teamId, new()
        {
            Sides = new()
            {
                ["T"] = Side(MapSide.T, _player, _coach, null, null, null),
                ["CT"] = Side(MapSide.CT, null, _player, null, null, _coach)
            }
        });

        Assert.True(saved.Success, saved.ErrorMessage);
        Assert.Equal([_player, _coach, null, null, null], await PlayerIdsAsync("T"));
        Assert.Equal([null, _player, null, null, _coach], await PlayerIdsAsync("CT"));
        var export = (await _db.AccountDataService().ExportAsync(_player)).Data!.Teams.Single();
        Assert.Equal(("Entry", "B anchor"), (export.StratbookPositionT, export.StratbookPositionCT));
    }

    [Fact]
    public async Task Only_managers_assign_and_only_people_on_the_team()
    {
        var service = _db.StratbookService();
        await service.SavePositionsAsync(_owner, _teamId, Players(_owner, null, null, null, null));

        Assert.Equal(ErrorType.Forbidden, (await service.SavePositionsAsync(_player, _teamId, Players(_player, null, null, null, null))).ErrorType);
        // One wrong player on one side saves neither side.
        Assert.False((await service.SavePositionsAsync(_owner, _teamId, new()
        {
            Sides = new()
            {
                ["T"] = Side(MapSide.T, _coach, null, null, null, null),
                ["CT"] = Side(MapSide.CT, _outsider, null, null, null, null)
            }
        })).Success);

        Assert.Equal([_owner, null, null, null, null], await PlayerIdsAsync("T"));
        Assert.Equal(new string?[5], await PlayerIdsAsync("CT"));
    }

    [Fact]
    public async Task An_assignment_goes_when_the_player_leaves_or_deletes_their_account()
    {
        await _db.StratbookService().SavePositionsAsync(_owner, _teamId, new()
        {
            Sides = new()
            {
                ["T"] = new() { Names = ["Entry", "Rifler", "Support", "Lurker", "AWP"], PlayerIds = [_owner, _coach, _player, null, null] },
                ["CT"] = Side(MapSide.CT, _player, _coach, _owner, null, null)
            }
        });
        Assert.Equal("Rifler", (await _db.AccountDataService().ExportAsync(_coach)).Data!.Teams.Single().StratbookPositionT);

        _db.RemoveMember(_teamId, _player);
        Assert.True((await _db.AccountDataService().DeleteAccountAsync(_coach)).Success);

        Assert.Equal([_owner, null, null, null, null], await PlayerIdsAsync("T", _owner));
        Assert.Equal([null, null, _owner, null, null], await PlayerIdsAsync("CT", _owner));
    }

    [Fact]
    public void A_player_has_one_position_per_side_and_every_position_is_accounted_for()
    {
        var validator = new SaveStratPositionsDtoValidator();
        Assert.True(validator.Validate(Players("a", null, null, "b", null)).IsValid);
        Assert.True(validator.Validate(Names("CT", "a", "b", "c", "d", "e")).IsValid);
        Assert.False(validator.Validate(Players("a", null, "a", null, null)).IsValid);
        Assert.False(validator.Validate(Players("a")).IsValid);
        Assert.False(validator.Validate(Names("Both", "a", "b", "c", "d", "e")).IsValid);
        Assert.False(validator.Validate(Names("T", "a", "b", "c", "d", " ")).IsValid);
        Assert.False(validator.Validate(new SaveStratPositionsDto()).IsValid);
        Assert.False(validator.Validate(new SaveStratPositionsDto { Sides = null! }).IsValid);
        Assert.False(validator.Validate(new SaveStratPositionsDto { Sides = new() { ["T"] = null! } }).IsValid);
    }

    [Fact]
    public async Task Every_member_adds_notes_and_deletes_their_own()
    {
        var id = await AddAsync(Strat());
        var service = _db.StratbookService();

        var mine = await service.AddNoteAsync(_player, _teamId, id, new() { Text = "  Can I take ramp instead?  " });
        Assert.True(mine.Success, mine.ErrorMessage);
        Assert.Equal(("Can I take ramp instead?", "player", _player), (mine.Data!.Text, mine.Data.AuthorName, mine.Data.AuthorId));
        var coachs = (await service.AddNoteAsync(_coach, _teamId, id, new() { Text = "Yes" })).Data!;

        var notes = (await service.GetNotesAsync(_player, _teamId, id)).Data!;
        Assert.Equal(["Can I take ramp instead?", "Yes"], notes.Select(n => n.Text));
        Assert.Equal(2, (await GetAsync()).Strats.Single().NoteCount);

        // A Player can't delete someone else's note; a manager can delete anyone's.
        Assert.False((await service.DeleteNoteAsync(_player, _teamId, id, coachs.Id)).Success);
        Assert.True((await service.DeleteNoteAsync(_player, _teamId, id, mine.Data.Id)).Success);
        var again = (await service.AddNoteAsync(_player, _teamId, id, new() { Text = "Thanks" })).Data!;
        Assert.True((await service.DeleteNoteAsync(_owner, _teamId, id, again.Id)).Success);
        Assert.Equal(["Yes"], (await service.GetNotesAsync(_player, _teamId, id)).Data!.Select(n => n.Text));
    }

    [Fact]
    public async Task Notes_stay_when_their_writer_leaves_and_go_when_they_delete_their_account()
    {
        var id = await AddAsync(Strat());
        await _db.StratbookService().AddNoteAsync(_player, _teamId, id, new() { Text = "Remember the flash" });
        await _db.StratbookService().AddNoteAsync(_coach, _teamId, id, new() { Text = "Good one" });

        _db.RemoveMember(_teamId, _player);
        Assert.Equal(["player", "coach"], (await _db.StratbookService().GetNotesAsync(_owner, _teamId, id)).Data!.Select(n => n.AuthorName));

        var export = await _db.AccountDataService().ExportAsync(_coach);
        Assert.Equal("Good one", Assert.Single(export.Data!.StratNotes).Text);

        Assert.True((await _db.AccountDataService().DeleteAccountAsync(_coach)).Success);
        Assert.Equal(["Remember the flash"], (await _db.StratbookService().GetNotesAsync(_owner, _teamId, id)).Data!.Select(n => n.Text));
    }

    [Fact]
    public async Task Deleting_a_strat_or_the_team_removes_everything_with_it()
    {
        var id = await AddAsync(Strat());
        await _db.StratbookService().AddNoteAsync(_player, _teamId, id, new() { Text = "Note" });
        await _db.StratbookService().AddRoundTypeAsync(_owner, _teamId, new() { Name = "Eco" });
        await _db.StratbookService().SavePositionsAsync(_owner, _teamId, new() { Sides = new() { ["CT"] = new() { Names = ["a", "b", "c", "d", "e"], PlayerIds = [_owner, _player, null, null, null] } } });

        Assert.True((await _db.StratbookService().DeleteStratAsync(_owner, _teamId, id)).Success);
        await using (var context = _db.CreateContext())
            Assert.Empty(context.StratNotes);

        await AddAsync(Strat());
        Assert.True((await _db.TeamService().DeleteTeamAsync(_teamId, _owner)).Success);
        await using (var context = _db.CreateContext())
        {
            Assert.Empty(context.Strats);
            Assert.Empty(context.StratRoundTypes);
            Assert.Empty(context.StratPositions);
            Assert.Empty(context.StratAssignments);
        }
    }

    [Fact]
    public async Task A_team_cannot_go_past_the_strat_limit()
    {
        await using (var context = _db.CreateContext())
        {
            context.Strats.AddRange(Enumerable.Range(0, StratLimits.MaxStrats).Select(i => new Strat
            {
                TeamId = _teamId, MapName = "Mirage", Side = MapSide.T, RoundType = "Setround", Name = $"Strat {i}"
            }));
            await context.SaveChangesAsync();
        }

        var result = await _db.StratbookService().AddStratAsync(_owner, _teamId, Strat());

        Assert.False(result.Success);
        await using (var context = _db.CreateContext())
            Assert.Equal(StratLimits.MaxStrats, await context.Strats.CountAsync());
    }

    [Fact]
    public async Task Notes_added_at_the_same_time_are_all_saved()
    {
        var id = await AddAsync(Strat());

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(i =>
            _db.StratbookService().AddNoteAsync(i % 2 == 0 ? _player : _coach, _teamId, id, new() { Text = $"Note {i}" })));

        // On SQLite writes queue behind each other; on Postgres a lost race reports a conflict instead of a 500.
        Assert.All(results, r => Assert.True(r.Success || r.ErrorType == ErrorType.Conflict, r.ErrorMessage));
        var saved = (await _db.StratbookService().GetNotesAsync(_owner, _teamId, id)).Data!;
        Assert.Equal(results.Count(r => r.Success), saved.Count);
    }

    [Theory]
    [InlineData("https://youtu.be/abc", true)]
    [InlineData("http://example.com/strat", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("ftp://example.com/file", false)]
    [InlineData("youtube.com/watch?v=abc", false)]
    public void Only_web_links_are_accepted(string link, bool valid)
    {
        var dto = Strat();
        dto.Link = link;
        Assert.Equal(valid, new SaveStratDtoValidator().Validate(dto).IsValid);
    }

    [Fact]
    public void A_strat_needs_a_known_map_a_side_a_name_and_at_most_five_positions()
    {
        var validator = new SaveStratDtoValidator();
        Assert.True(validator.Validate(Strat()).IsValid);
        Assert.False(validator.Validate(Strat(map: "Cache")).IsValid);
        Assert.False(validator.Validate(Strat(side: "Both")).IsValid);
        Assert.False(validator.Validate(Strat(name: "  ")).IsValid);
        var six = Strat();
        six.Positions = ["1", "2", "3", "4", "5", "6"];
        Assert.False(validator.Validate(six).IsValid);
        var status = Strat();
        status.Status = "Maybe";
        Assert.False(validator.Validate(status).IsValid);
    }
}
