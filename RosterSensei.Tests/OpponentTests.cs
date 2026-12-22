using Microsoft.EntityFrameworkCore;
using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Validators;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using RosterSensei.Tests.Infrastructure;

namespace RosterSensei.Tests;

// Opponents: made from the names on matches, with the record against them, notes, renaming and merging.
public class OpponentTests : IDisposable
{
    private const string Link = "https://scrims.example.com/calendar.ics";

    private readonly TestDatabase _db = new();
    private readonly string _owner;
    private readonly string _player;
    private readonly string _outsider;
    private readonly int _teamId;

    public OpponentTests()
    {
        _owner = _db.AddUser("owner");
        _player = _db.AddUser("player");
        _outsider = _db.AddUser("outsider");
        _teamId = _db.AddTeam(_owner, (_player, TeamRole.Player));
    }

    public void Dispose() => _db.Dispose();

    private async Task<MatchDto> PlayAsync(string opponent, int ours, int theirs, int daysAgo = 1, string map = "Mirage")
    {
        var date = DateTime.UtcNow.Date.AddDays(-daysAgo);
        var added = await _db.MatchService().AddMatchAsync(_owner, _teamId, new CreateMatchDto
        {
            OpponentName = opponent,
            ScheduledDate = date,
            PlayedDate = date,
            Status = MatchStatus.Finished,
            BestOf = 1,
            Maps = [new() { MapName = map, OurScore = ours, OpponentScore = theirs }]
        });
        Assert.True(added.Success, added.ErrorMessage);
        return added.Data!;
    }

    private async Task<MatchDto> ScheduleAsync(string opponent)
    {
        var added = await _db.MatchService().AddMatchAsync(_owner, _teamId, new CreateMatchDto
        {
            OpponentName = opponent, ScheduledDate = DateTime.UtcNow.AddDays(2), Status = MatchStatus.Scheduled
        });
        Assert.True(added.Success, added.ErrorMessage);
        return added.Data!;
    }

    private async Task<List<OpponentDto>> OpponentsAsync() => (await _db.OpponentService().GetAsync(_player, _teamId)).Data!;

    private async Task<List<MatchDto>> MatchesAsync() => (await _db.MatchService().GetTeamMatchesAsync(_owner, _teamId)).Data!;

    private Task<Result<string>> SaveAsync(OpponentDto opponent, string? name = null, string? notes = null) =>
        _db.OpponentService().UpdateAsync(_owner, _teamId, opponent.Id, new() { Name = name ?? opponent.Name, Notes = notes, Version = opponent.Version });

    [Fact]
    public async Task Matches_against_the_same_name_share_an_opponent_and_its_record()
    {
        await PlayAsync("Natus Vincere", 13, 7, daysAgo: 4);
        await PlayAsync("natus  vincere ", 5, 13, daysAgo: 3, map: "Nuke");
        await PlayAsync("NatusVincere", 13, 11, daysAgo: 2);
        await PlayAsync("Osaka Oni", 13, 2);
        var next = await ScheduleAsync("NATUS VINCERE");

        var opponents = await OpponentsAsync();

        Assert.Equal(["Natus Vincere", "Osaka Oni"], opponents.Select(o => o.Name));
        var navi = opponents[0];
        Assert.Equal((3, 2, 1, 0), (navi.Played, navi.Wins, navi.Losses, navi.Draws));
        Assert.Equal(["13 - 11", "5 - 13", "13 - 7"], navi.RecentResults.Select(r => r.FinalScore));
        Assert.Equal([next.Id], navi.Upcoming.Select(m => m.MatchId));
        Assert.Equal(("Mirage", 2, 2, 26, 18), (navi.Maps[0].MapName, navi.Maps[0].Played, navi.Maps[0].Wins, navi.Maps[0].RoundsWon, navi.Maps[0].RoundsLost));
        Assert.Equal("Nuke", navi.Maps[1].MapName);
        // Every match shows the opponent's own spelling.
        Assert.All((await MatchesAsync()).Where(m => m.OpponentId == navi.Id), m => Assert.Equal("Natus Vincere", m.OpponentName));
    }

    [Fact]
    public async Task Two_teams_never_share_an_opponent()
    {
        var other = _db.AddTeam(_outsider);
        await PlayAsync("NAVI", 13, 7);
        await _db.MatchService().AddMatchAsync(_outsider, other, new() { OpponentName = "NAVI", ScheduledDate = DateTime.UtcNow.AddDays(1) });

        var theirs = Assert.Single((await _db.OpponentService().GetAsync(_outsider, other)).Data!);
        var ours = Assert.Single(await OpponentsAsync());

        Assert.NotEqual(ours.Id, theirs.Id);
        Assert.Equal(0, theirs.Played);
        Assert.Equal(ErrorType.Forbidden, (await _db.OpponentService().GetAsync(_outsider, _teamId)).ErrorType);
        // Not through merging either.
        Assert.Equal(ErrorType.NotFound, (await _db.OpponentService().MergeAsync(_owner, _teamId, ours.Id, new() { IntoOpponentId = theirs.Id })).ErrorType);
        Assert.Equal(ErrorType.NotFound, (await _db.OpponentService().UpdateAsync(_owner, _teamId, theirs.Id, new() { Name = "X" })).ErrorType);
    }

    [Theory]
    [InlineData("TBD")]
    [InlineData("tba")]
    [InlineData("Unknown opponent")]
    public async Task A_placeholder_is_not_an_opponent(string name)
    {
        var match = await ScheduleAsync(name);

        Assert.Null(match.OpponentId);
        Assert.Equal(name, match.OpponentName);
        Assert.Empty(await OpponentsAsync());
        Assert.False(new UpdateOpponentDtoValidator().Validate(new UpdateOpponentDto { Name = name }).IsValid);
    }

    [Fact]
    public async Task Correcting_the_name_on_a_match_moves_it_to_the_other_opponent()
    {
        await PlayAsync("NAVI", 13, 7);
        var typo = await ScheduleAsync("NAVVI");

        var edited = await _db.MatchService().UpdateMatchAsync(_owner, _teamId, typo.Id, new()
        {
            OpponentName = "navi", ScheduledDate = typo.ScheduledDate, Status = MatchStatus.Scheduled, Version = typo.Version
        });

        Assert.True(edited.Success, edited.ErrorMessage);
        Assert.Equal("NAVI", edited.Data!.OpponentName);
        // The misspelled one has nothing left to show, and doesn't stand in the way of its name.
        var navi = Assert.Single(await OpponentsAsync());
        Assert.True((await SaveAsync(navi, name: "NAVVI")).Success);
        Assert.Equal("NAVVI", Assert.Single(await OpponentsAsync()).Name);
    }

    [Fact]
    public async Task Renaming_changes_its_matches_and_the_old_name_still_counts()
    {
        var match = await PlayAsync("NAVI", 13, 7);
        var navi = Assert.Single(await OpponentsAsync());

        Assert.True((await SaveAsync(navi, name: "Natus Vincere", notes: " Fast B on Mirage ")).Success);
        await PlayAsync("navi", 13, 9);

        var renamed = Assert.Single(await OpponentsAsync());
        Assert.Equal(("Natus Vincere", "Fast B on Mirage", 2), (renamed.Name, renamed.Notes, renamed.Wins));
        Assert.Equal(["NAVI"], renamed.OtherNames.Select(n => n.Name));
        var matches = await MatchesAsync();
        Assert.All(matches, m => Assert.Equal("Natus Vincere", m.OpponentName));
        // An edit of the match opened before the rename is refused.
        Assert.Equal(match.Version + 1, matches.Single(m => m.Id == match.Id).Version);
    }

    [Fact]
    public async Task A_name_another_opponent_has_is_refused_and_so_is_an_old_version()
    {
        await PlayAsync("NAVI", 13, 7);
        await PlayAsync("Osaka Oni", 13, 7);
        var navi = (await OpponentsAsync())[0];

        var taken = await SaveAsync(navi, name: "osaka oni");
        Assert.True((await SaveAsync(navi, notes: "First")).Success);
        var stale = await SaveAsync(navi, notes: "Second");

        Assert.Contains("Merge the two", taken.ErrorMessage);
        Assert.Equal(ErrorType.Conflict, stale.ErrorType);
        Assert.Equal("First", (await OpponentsAsync())[0].Notes);
    }

    [Fact]
    public async Task Merging_joins_records_notes_and_names()
    {
        await PlayAsync("NAVI", 13, 7);
        await PlayAsync("Natus Vincere", 4, 13);
        var opponents = await OpponentsAsync();
        var (full, shortName) = (opponents.Single(o => o.Name == "Natus Vincere"), opponents.Single(o => o.Name == "NAVI"));
        await SaveAsync(full, notes: "Likes Nuke");
        await SaveAsync(shortName, notes: "Bans Inferno");

        var merged = await _db.OpponentService().MergeAsync(_owner, _teamId, shortName.Id, new() { IntoOpponentId = full.Id });
        await PlayAsync("navi", 13, 12);

        Assert.True(merged.Success, merged.ErrorMessage);
        var left = Assert.Single(await OpponentsAsync());
        Assert.Equal((full.Id, "Natus Vincere", 2, 1), (left.Id, left.Name, left.Wins, left.Losses));
        Assert.Equal("Likes Nuke\n\nBans Inferno", left.Notes);
        var other = Assert.Single(left.OtherNames);
        Assert.Equal("NAVI", other.Name);

        // Taking the name off again: new matches get their own opponent, saved ones stay.
        Assert.True((await _db.OpponentService().RemoveNameAsync(_owner, _teamId, left.Id, other.Id)).Success);
        await PlayAsync("NAVI", 1, 13);
        Assert.Equal([("Natus Vincere", 3), ("NAVI", 1)], (await OpponentsAsync()).Select(o => (o.Name, o.Played)));
    }

    [Fact]
    public async Task Merging_is_refused_when_the_notes_dont_fit_together()
    {
        await PlayAsync("NAVI", 13, 7);
        await PlayAsync("Natus Vincere", 4, 13);
        var opponents = await OpponentsAsync();
        foreach (var opponent in opponents)
            await SaveAsync(opponent, notes: new string('x', OpponentLimits.MaxNotesLength / 2));

        var merged = await _db.OpponentService().MergeAsync(_owner, _teamId, opponents[0].Id, new() { IntoOpponentId = opponents[1].Id });

        Assert.False(merged.Success);
        Assert.Equal(2, (await OpponentsAsync()).Count);
    }

    [Fact]
    public async Task The_opponents_own_name_cant_be_taken_off()
    {
        await PlayAsync("NAVI", 13, 7);
        var navi = Assert.Single(await OpponentsAsync());
        using var context = _db.CreateContext();
        var nameId = context.OpponentNames.Single().Id;

        Assert.Equal(ErrorType.NotFound, (await _db.OpponentService().RemoveNameAsync(_owner, _teamId, navi.Id, nameId)).ErrorType);
    }

    [Fact]
    public async Task Players_can_read_but_not_change_opponents()
    {
        await PlayAsync("NAVI", 13, 7);
        await PlayAsync("Osaka Oni", 13, 7);
        var opponents = await OpponentsAsync();

        var saved = await _db.OpponentService().UpdateAsync(_player, _teamId, opponents[0].Id, new() { Name = "X", Version = 0 });
        var merged = await _db.OpponentService().MergeAsync(_player, _teamId, opponents[0].Id, new() { IntoOpponentId = opponents[1].Id });

        Assert.Equal(ErrorType.Forbidden, saved.ErrorType);
        Assert.Equal(ErrorType.Forbidden, merged.ErrorType);
        Assert.Equal(2, (await OpponentsAsync()).Count);
    }

    [Fact]
    public async Task A_linked_calendar_finds_known_opponents_and_matches_keep_following_after_a_merge()
    {
        static string Event(string uid, string opponent, string day) =>
            $"BEGIN:VEVENT\r\nUID:{uid}\r\nDTSTART:202611{day}T180000Z\r\nDTEND:202611{day}T200000Z\r\nSUMMARY:Scrim vs {opponent}\r\nEND:VEVENT\r\n";
        void Serve(params string[] events) =>
            _db.CalendarFetcher.Calendars[Link] = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//test//EN\r\n" + string.Concat(events) + "END:VCALENDAR\r\n";
        async Task SyncAsync()
        {
            _db.Time.Advance(TimeSpan.FromMinutes(16));
            Assert.True((await _db.CalendarFeedService().SyncDueAsync(_player, _teamId)).Success);
        }

        await PlayAsync("Natus Vincere", 13, 7);
        // FakeTime starts on 19 November 2026.
        Serve(Event("a", "NAVI", "20"), Event("b", "navi", "21"), Event("c", "NATUS VINCERE", "22"));
        await _db.CalendarFeedService().CreateAsync(_owner, _teamId, new()
        {
            Name = "Pracc", Url = Link, EventTypeId = _db.TypeId(_teamId, EventTypePreset.Pracc), CreateMatches = true, TimeZone = "Europe/Sarajevo"
        });
        var opponents = await OpponentsAsync();
        Assert.Equal(["Natus Vincere", "NAVI"], opponents.Select(o => o.Name));

        await _db.OpponentService().MergeAsync(_owner, _teamId, opponents[1].Id, new() { IntoOpponentId = opponents[0].Id });
        var versions = (await MatchesAsync()).ToDictionary(m => m.Id, m => m.Version);
        await SyncAsync();

        // Nothing changed in the calendar, so the merged name stays and no match is touched.
        var matches = await MatchesAsync();
        Assert.All(matches, m => Assert.Equal("Natus Vincere", m.OpponentName));
        Assert.All(matches, m => Assert.Equal(versions[m.Id], m.Version));

        // The event is now against someone else: its match follows.
        Serve(Event("a", "Osaka Oni", "20"), Event("b", "navi", "21"), Event("c", "NATUS VINCERE", "22"));
        await SyncAsync();
        Assert.Single(await MatchesAsync(), m => m.OpponentName == "Osaka Oni");
    }

    [Fact]
    public async Task Deleting_the_team_takes_its_opponents_along()
    {
        await PlayAsync("NAVI", 13, 7);

        var deleted = await _db.TeamService().DeleteTeamAsync(_teamId, _owner);

        Assert.True(deleted.Success, deleted.ErrorMessage);
        using var context = _db.CreateContext();
        Assert.False(await context.Opponents.AnyAsync() || await context.OpponentNames.AnyAsync());
    }
}
