using Ical.Net.CalendarComponents;
using RosterSensei.Application.Common;
using RosterSensei.Application.Interfaces;
using RosterSensei.Application.Services;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using RosterSensei.Infrastructure.Repositories;
using RosterSensei.Tests.Infrastructure;
using IcalCalendar = Ical.Net.Calendar;

namespace RosterSensei.Tests;

public class CalendarSubscriptionTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly string _owner;
    private readonly string _player;
    private readonly int _teamId;

    // FakeTime starts at Thursday 19 November 2026, 12:00 UTC.
    private DateTime Now => _db.Time.GetUtcNow().UtcDateTime;

    public CalendarSubscriptionTests()
    {
        _owner = _db.AddUser("owner");
        _player = _db.AddUser("player");
        _teamId = _db.AddTeam(_owner, (_player, TeamRole.Player));
    }

    public void Dispose() => _db.Dispose();

    private sealed class FakeTokenProtector : ICalendarTokenProtector
    {
        public string Protect(string token) => "protected:" + token;
        public string? Unprotect(string protectedToken) =>
            protectedToken.StartsWith("protected:") ? protectedToken["protected:".Length..] : null;
    }

    private CalendarSubscriptionService Service() =>
        new(new CalendarSubscriptionRepository(_db.CreateContext()), new FakeTokenProtector(), _db.Time);

    private async Task<string> LinkOfAsync(string userId)
    {
        var result = await Service().ResetAsync(userId);
        Assert.True(result.Success, result.ErrorMessage);
        return result.Data!.Token!;
    }

    private async Task<List<CalendarEvent>> CalendarAsync(string token)
    {
        var ics = await Service().GetCalendarAsync(token);
        Assert.NotNull(ics);
        return IcalCalendar.Load(ics)!.Events.OrderBy(e => e.Start!.AsUtc).ToList();
    }

    private int AddEvent(int teamId, EventTypePreset preset, string title, DateTime start, TimeSpan length, string? description = null)
    {
        var typeId = _db.TypeId(teamId, preset);
        using var context = _db.CreateContext();
        var teamEvent = new TeamEvent
        {
            TeamId = teamId, EventTypeId = typeId, Title = title, Description = description,
            StartTime = start, EndTime = start + length, CreatedByUserId = _owner
        };
        context.TeamEvents.Add(teamEvent);
        context.SaveChanges();
        return teamEvent.Id;
    }

    private void AddMatch(int teamId, string opponent, DateTime at, MatchStatus status = MatchStatus.Scheduled, int ours = 0, int theirs = 0)
    {
        using var context = _db.CreateContext();
        context.Matches.Add(new Match
        {
            TeamId = teamId, OpponentName = opponent, ScheduledDate = at, Status = status, Type = MatchKind.Scrim,
            OurScore = ours, OpponentScore = theirs
        });
        context.SaveChanges();
    }

    private void AddRecordedMatchType(int teamId)
    {
        using var context = _db.CreateContext();
        context.TeamEventTypes.Add(new TeamEventType
        {
            TeamId = teamId, Name = "Recorded Match", Color = "#06B6D4", Preset = EventTypePreset.RecordedMatch
        });
        context.SaveChanges();
    }

    [Fact]
    public async Task The_link_gives_the_teams_events_with_the_type_name_for_untitled_ones()
    {
        AddEvent(_teamId, EventTypePreset.Pracc, "", Now.AddDays(1), TimeSpan.FromHours(2), "Bring, your; headset");
        AddEvent(_teamId, EventTypePreset.VodReview, "Review vs Tokyo Ronin", Now.AddDays(2), TimeSpan.FromHours(1));
        // Outside what the calendar covers.
        AddEvent(_teamId, EventTypePreset.Pracc, "Long ago", Now.AddDays(-60), TimeSpan.FromHours(1));
        AddEvent(_teamId, EventTypePreset.Pracc, "Far ahead", Now.AddDays(400), TimeSpan.FromHours(1));

        var events = await CalendarAsync(await LinkOfAsync(_player));

        Assert.Equal(["Pracc", "Review vs Tokyo Ronin"], events.Select(e => e.Summary));
        Assert.Equal("Bring, your; headset", events[0].Description);
        Assert.Equal(Now.AddDays(1), events[0].Start!.AsUtc);
        Assert.Equal(Now.AddDays(1).AddHours(2), events[0].End!.AsUtc);
        Assert.All(events, e => Assert.EndsWith("@rostersensei", e.Uid));
    }

    [Fact]
    public async Task The_calendar_is_named_after_the_team_and_names_teams_when_there_are_several()
    {
        var token = await LinkOfAsync(_player);
        var ics = await Service().GetCalendarAsync(token);
        Assert.Contains("X-WR-CALNAME:Team of owner (Roster Sensei)", ics);

        var other = _db.AddUser("other");
        var secondTeam = _db.AddTeam(other, (_player, TeamRole.Player));
        AddEvent(secondTeam, EventTypePreset.Pracc, "Pracc", Now.AddDays(1), TimeSpan.FromHours(1));
        AddEvent(_teamId, EventTypePreset.Theory, "Anubis", Now.AddDays(2), TimeSpan.FromHours(1));

        var events = await CalendarAsync(token);

        Assert.Equal(["Team of other: Pracc", "Team of owner: Anubis"], events.Select(e => e.Summary));
        Assert.Contains("X-WR-CALNAME:Roster Sensei", await Service().GetCalendarAsync(token));
    }

    [Fact]
    public async Task An_event_on_an_off_day_is_marked_cancelled()
    {
        var start = new DateTime(2026, 11, 21, 18, 0, 0, DateTimeKind.Utc);
        AddEvent(_teamId, EventTypePreset.Pracc, "Pracc", start, TimeSpan.FromHours(2));
        using (var context = _db.CreateContext())
        {
            context.TeamOffDays.Add(new TeamOffDay
            {
                TeamId = _teamId, Date = new DateOnly(2026, 11, 21), CreatedByUserId = _owner,
                StartTime = start.Date, EndTime = start.Date.AddDays(1)
            });
            context.SaveChanges();
        }

        var cancelled = Assert.Single(await CalendarAsync(await LinkOfAsync(_player)));

        Assert.Equal("Cancelled: Pracc", cancelled.Summary);
        Assert.Equal("CANCELLED", cancelled.Status);
    }

    [Fact]
    public async Task Recorded_matches_show_like_on_the_calendar_page_and_replace_the_scrim_they_start_in()
    {
        var scrimStart = Now.AddDays(1);
        AddEvent(_teamId, EventTypePreset.OfficialMatch, "Cup match", scrimStart, TimeSpan.FromHours(3));
        AddMatch(_teamId, "Osaka Oni", scrimStart.AddMinutes(30));
        AddMatch(_teamId, "Tokyo Ronin", Now.AddDays(-2), MatchStatus.Finished, 2, 1);
        AddMatch(_teamId, "Kyoto Kami", Now.AddDays(3), MatchStatus.Cancelled);
        var token = await LinkOfAsync(_player);

        // Without the Recorded Match type, the calendar page shows no matches, so neither does the link.
        Assert.Equal(["Cup match"], (await CalendarAsync(token)).Select(e => e.Summary));

        AddRecordedMatchType(_teamId);
        var events = await CalendarAsync(token);

        Assert.Equal(["vs Tokyo Ronin (2 - 1)", "vs Osaka Oni"], events.Select(e => e.Summary));
        Assert.Equal(scrimStart.AddMinutes(30), events[1].Start!.AsUtc);
        Assert.Equal(scrimStart.AddMinutes(150), events[1].End!.AsUtc);
    }

    [Fact]
    public async Task A_new_link_replaces_the_old_one_and_turning_it_off_stops_it()
    {
        var first = await LinkOfAsync(_player);
        Assert.Equal(first, (await Service().GetAsync(_player)).Data!.Token);

        var second = await LinkOfAsync(_player);

        Assert.NotEqual(first, second);
        Assert.Null(await Service().GetCalendarAsync(first));
        Assert.NotNull(await Service().GetCalendarAsync(second));
        Assert.Equal(second, (await Service().GetAsync(_player)).Data!.Token);

        Assert.True((await Service().TurnOffAsync(_player)).Success);

        Assert.Null(await Service().GetCalendarAsync(second));
        Assert.Null((await Service().GetAsync(_player)).Data!.Token);
    }

    [Fact]
    public async Task Leaving_the_team_takes_its_events_out_of_the_calendar()
    {
        AddEvent(_teamId, EventTypePreset.Pracc, "Pracc", Now.AddDays(1), TimeSpan.FromHours(1));
        var token = await LinkOfAsync(_player);
        Assert.Single(await CalendarAsync(token));

        Assert.True((await _db.TeamService().LeaveTeamAsync(_teamId, _player)).Success);

        Assert.Empty(await CalendarAsync(token));
    }

    [Fact]
    public async Task Deleting_the_account_stops_the_link()
    {
        var token = await LinkOfAsync(_player);

        Assert.True((await _db.AccountDataService().DeleteAccountAsync(_player)).Success);

        Assert.Null(await Service().GetCalendarAsync(token));
        Assert.False((await Service().ResetAsync(_player)).Success);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("../../etc/passwd")]
    public async Task A_made_up_link_gives_nothing(string token)
    {
        await LinkOfAsync(_player);

        Assert.Null(await Service().GetCalendarAsync(token));
        Assert.Null(await Service().GetCalendarAsync(InviteToken.New()));
    }

    [Fact]
    public void Long_lines_are_folded_without_splitting_a_character()
    {
        var title = string.Concat(Enumerable.Repeat("Šta ima, ekipa; ", 10));
        var ics = IcsWriter.Write("Test", [new IcsEvent("a@test", title, "line one\nline two", Now, Now.AddHours(1), 0, false)], Now);

        Assert.All(ics.Split("\r\n"), line => Assert.True(System.Text.Encoding.UTF8.GetByteCount(line) <= 75, line));
        var read = Assert.Single(IcalCalendar.Load(ics)!.Events);
        Assert.Equal(title, read.Summary);
        Assert.Equal("line one\nline two", read.Description);
    }
}
