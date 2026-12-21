using Microsoft.EntityFrameworkCore;
using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using RosterSensei.Tests.Infrastructure;

namespace RosterSensei.Tests;

// Notifications about the team's schedule and results, and the settings that turn each kind off.
public class TeamNotificationTests : IDisposable
{
    private const string Link = "https://scrims.example.com/api/matches/abc123/calendar.ics";

    private readonly TestDatabase _db = new();
    private readonly string _owner;
    private readonly string _officer;
    private readonly string _player;
    private readonly string _coach;
    private readonly string _outsider;
    private readonly int _teamId;

    // FakeTime starts at Thursday 19 November 2026, 12:00 UTC.
    private DateTime Now => _db.Time.GetUtcNow().UtcDateTime;

    public TeamNotificationTests()
    {
        _owner = _db.AddUser("owner");
        _officer = _db.AddUser("officer");
        _player = _db.AddUser("player");
        _coach = _db.AddUser("coach");
        _outsider = _db.AddUser("outsider");
        _teamId = _db.AddTeam(_owner, (_officer, TeamRole.Officer), (_player, TeamRole.Player), (_coach, TeamRole.Coach));
        _db.AddTeam(_outsider);
    }

    public void Dispose() => _db.Dispose();

    private Task<List<NotificationDto>> Bell(string userId) => _db.NotificationService().GetMineAsync(userId);

    private SaveTeamEventDto NewEvent(DateTime start, string title = "Practice", int? version = null) => new()
    {
        Title = title,
        StartTime = start,
        EndTime = start.AddHours(2),
        EventTypeId = _db.TypeId(_teamId, EventTypePreset.Pracc),
        Version = version
    };

    private async Task<MatchDto> AddScheduledAsync(DateTime when, params string[] lineup)
    {
        var created = await _db.MatchService().AddMatchAsync(_owner, _teamId, new CreateMatchDto
        {
            OpponentName = "Tokyo Ronin",
            ScheduledDate = when,
            Status = MatchStatus.Scheduled,
            Type = MatchKind.Scrim,
            BestOf = 1,
            Lineup = lineup.Select(id => new LineupPlayerDto { UserId = id }).ToList()
        });
        Assert.True(created.Success, created.ErrorMessage);
        return created.Data!;
    }

    private static UpdateMatchDto Edit(MatchDto match, MatchStatus status, DateTime? date = null, int ourScore = 0, int opponentScore = 0) => new()
    {
        Version = match.Version,
        OpponentName = match.OpponentName,
        ScheduledDate = date ?? match.ScheduledDate,
        PlayedDate = status == MatchStatus.Finished ? match.ScheduledDate : null,
        Status = status,
        Type = MatchKind.Scrim,
        BestOf = 1,
        OurScore = ourScore,
        OpponentScore = opponentScore
    };

    private Task TurnOff(string userId, Action<NotificationSettingsDto> change)
    {
        var settings = new NotificationSettingsDto { AvailabilityReminders = true, NewSchedule = true, ScheduleChanges = true, Results = true, Lineups = true };
        change(settings);
        return _db.NotificationService().SaveSettingsAsync(userId, settings);
    }

    [Fact]
    public async Task A_new_event_tells_the_rest_of_the_team_but_not_whoever_added_it()
    {
        var start = Now.AddDays(2);
        var created = await _db.EventService().CreateEventAsync(_owner, _teamId, NewEvent(start));
        Assert.True(created.Success, created.ErrorMessage);

        Assert.Empty(await Bell(_owner));
        Assert.Empty(await Bell(_outsider));
        foreach (var member in new[] { _officer, _player, _coach })
        {
            var notification = Assert.Single(await Bell(member));
            Assert.Equal("EventScheduled", notification.Type);
            Assert.Equal(_teamId, notification.TeamId);
            Assert.Equal("Practice", notification.Data["title"]);
            Assert.Equal(created.Data!.Id.ToString(), notification.Data["eventId"]);
            Assert.Equal(start.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"), notification.Data["start"]);
            Assert.Equal("owner", notification.Data["by"]);
        }
    }

    [Fact]
    public async Task An_event_without_a_title_is_named_after_its_type()
    {
        await _db.EventService().CreateEventAsync(_owner, _teamId, NewEvent(Now.AddDays(2), title: ""));

        Assert.False(string.IsNullOrEmpty(Assert.Single(await Bell(_player)).Data["title"]));
    }

    [Fact]
    public async Task Past_events_tell_nobody_anything()
    {
        var created = await _db.EventService().CreateEventAsync(_owner, _teamId, NewEvent(Now.AddDays(-3)));
        Assert.True(created.Success, created.ErrorMessage);
        Assert.True((await _db.EventService().DeleteEventAsync(_owner, _teamId, created.Data!.Id)).Success);

        Assert.Empty(await Bell(_player));
    }

    [Fact]
    public async Task Moving_an_event_again_or_then_cancelling_it_renews_one_notification()
    {
        var created = (await _db.EventService().CreateEventAsync(_owner, _teamId, NewEvent(Now.AddDays(2)))).Data!;
        var moved = await _db.EventService().UpdateEventAsync(_owner, _teamId, created.Id, NewEvent(Now.AddDays(3), version: created.Version));
        Assert.True(moved.Success, moved.ErrorMessage);
        await _db.NotificationService().MarkAllReadAsync(_player);

        // A new title alone isn't news.
        var renamed = await _db.EventService().UpdateEventAsync(_owner, _teamId, created.Id, NewEvent(Now.AddDays(3), "Scrim", moved.Data!.Version));
        Assert.True(renamed.Success, renamed.ErrorMessage);
        Assert.Equal(0, (await _db.NotificationService().GetUnreadCountAsync(_player)).Count);

        var movedAgain = await _db.EventService().UpdateEventAsync(_owner, _teamId, created.Id, NewEvent(Now.AddDays(4), "Scrim", renamed.Data!.Version));
        Assert.True(movedAgain.Success, movedAgain.ErrorMessage);
        var bell = await Bell(_player);
        Assert.Equal(["EventMoved", "EventScheduled"], bell.Select(n => n.Type));
        Assert.Null(bell[0].ReadAt);
        Assert.Equal(Now.AddDays(3).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"), bell[0].Data["previousStart"]);

        Assert.True((await _db.EventService().DeleteEventAsync(_officer, _teamId, created.Id)).Success);
        bell = await Bell(_player);
        Assert.Equal(["EventCancelled", "EventScheduled"], bell.Select(n => n.Type));
        Assert.Equal("officer", bell[0].Data["by"]);
        // The officer cancelled it, so their own bell only has the owner's changes.
        Assert.DoesNotContain(await Bell(_officer), n => n.Type == "EventCancelled");
    }

    [Fact]
    public async Task Players_put_in_a_new_match_hear_about_the_lineup_and_everyone_else_about_the_match()
    {
        var match = await AddScheduledAsync(Now.AddDays(2), _owner, _player);

        var player = Assert.Single(await Bell(_player));
        Assert.Equal("LineupAdded", player.Type);
        Assert.Equal(match.Id.ToString(), player.Data["matchId"]);
        Assert.Equal("Tokyo Ronin", player.Data["opponent"]);
        Assert.Equal("Scrim", player.Data["matchType"]);
        Assert.Equal("MatchScheduled", Assert.Single(await Bell(_officer)).Type);
        Assert.Equal("MatchScheduled", Assert.Single(await Bell(_coach)).Type);
        Assert.Empty(await Bell(_owner));
        Assert.Empty(await Bell(_outsider));
    }

    [Fact]
    public async Task Setting_a_lineup_tells_only_the_players_new_in_it()
    {
        var match = await AddScheduledAsync(Now.AddDays(2), _player);
        await _db.NotificationService().MarkAllReadAsync(_player);
        await _db.NotificationService().MarkAllReadAsync(_officer);

        var lineup = new SetMatchLineupDto { Players = [new() { UserId = _player }, new() { UserId = _officer }, new() { UserId = _owner }] };
        var set = await _db.MatchService().SetLineupAsync(_owner, _teamId, match.Id, lineup);
        Assert.True(set.Success, set.ErrorMessage);

        Assert.Equal(0, (await _db.NotificationService().GetUnreadCountAsync(_player)).Count);
        var officer = await Bell(_officer);
        Assert.Equal(["LineupAdded", "MatchScheduled"], officer.Select(n => n.Type));
        Assert.Empty(await Bell(_owner));
    }

    [Fact]
    public async Task Moving_cancelling_and_finishing_a_match_tell_the_team()
    {
        var match = await AddScheduledAsync(Now.AddDays(2));

        var moved = await _db.MatchService().UpdateMatchAsync(_owner, _teamId, match.Id, Edit(match, MatchStatus.Scheduled, Now.AddDays(3)));
        Assert.True(moved.Success, moved.ErrorMessage);
        Assert.Equal(["MatchMoved", "MatchScheduled"], (await Bell(_player)).Select(n => n.Type));

        var cancelled = await _db.MatchService().UpdateMatchAsync(_owner, _teamId, match.Id, Edit(moved.Data!, MatchStatus.Cancelled));
        Assert.True(cancelled.Success, cancelled.ErrorMessage);
        Assert.Equal(["MatchCancelled", "MatchScheduled"], (await Bell(_player)).Select(n => n.Type));

        var finished = await _db.MatchService().UpdateMatchAsync(_owner, _teamId, match.Id, Edit(cancelled.Data!, MatchStatus.Finished, ourScore: 13, opponentScore: 9));
        Assert.True(finished.Success, finished.ErrorMessage);
        var result = (await Bell(_player))[0];
        Assert.Equal("MatchResult", result.Type);
        Assert.Equal("13 - 9", result.Data["score"]);
        Assert.Equal("Win", result.Data["outcome"]);

        // Correcting the score of a finished match isn't a new result.
        var corrected = await _db.MatchService().UpdateMatchAsync(_owner, _teamId, match.Id, Edit(finished.Data!, MatchStatus.Finished, ourScore: 13, opponentScore: 11));
        Assert.True(corrected.Success, corrected.ErrorMessage);
        Assert.Single(await Bell(_player), n => n.Type == "MatchResult");
        Assert.Empty(await Bell(_owner));
    }

    [Fact]
    public async Task A_match_added_with_its_result_tells_the_team_the_result()
    {
        var added = await _db.MatchService().AddMatchAsync(_officer, _teamId, new CreateMatchDto
        {
            OpponentName = "Osaka Oni",
            ScheduledDate = Now.AddDays(-1),
            PlayedDate = Now.AddDays(-1),
            Status = MatchStatus.Finished,
            BestOf = 1,
            OurScore = 9,
            OpponentScore = 13,
            Lineup = [new() { UserId = _player, Played = true }]
        });
        Assert.True(added.Success, added.ErrorMessage);

        var result = Assert.Single(await Bell(_player));
        Assert.Equal("MatchResult", result.Type);
        Assert.Equal("Loss", result.Data["outcome"]);
        Assert.Empty(await Bell(_officer));
    }

    [Fact]
    public async Task Settings_start_all_on_and_each_kind_can_be_turned_off()
    {
        var defaults = await _db.NotificationService().GetSettingsAsync(_player);
        Assert.True(defaults is { AvailabilityReminders: true, NewSchedule: true, ScheduleChanges: true, Results: true, Lineups: true });

        await TurnOff(_player, s => s.NewSchedule = false);
        await TurnOff(_officer, s => s.Lineups = false);
        var saved = await _db.NotificationService().GetSettingsAsync(_player);
        Assert.False(saved.NewSchedule);
        Assert.True(saved.Lineups);

        await _db.EventService().CreateEventAsync(_owner, _teamId, NewEvent(Now.AddDays(2)));
        Assert.Empty(await Bell(_player));

        // Turning lineups off doesn't hide the match itself: the officer hears about it as a new match.
        await AddScheduledAsync(Now.AddDays(2), _officer);
        Assert.Equal(["MatchScheduled", "EventScheduled"], (await Bell(_officer)).Select(n => n.Type));

        // Saving again changes the same row.
        await TurnOff(_player, _ => { });
        Assert.True((await _db.NotificationService().GetSettingsAsync(_player)).NewSchedule);
    }

    [Fact]
    public async Task Players_who_turned_availability_reminders_off_get_neither_kind()
    {
        await TurnOff(_player, s => s.AvailabilityReminders = false);
        _db.Time.Now = new DateTimeOffset(2026, 11, 20, 13, 0, 0, TimeSpan.Zero);

        await _db.ReminderService().SendWeeklyRemindersAsync();
        Assert.Empty(await Bell(_player));
        Assert.Single(await Bell(_officer));

        var nudge = await _db.ReminderService().RemindAsync(_owner, _teamId, new DateOnly(2026, 11, 23));
        Assert.True(nudge.Success, nudge.ErrorMessage);
        Assert.Equal(1, nudge.Data!.Reminded);
        Assert.Empty(await Bell(_player));
    }

    [Fact]
    public async Task Linked_calendar_syncs_notify_nobody()
    {
        _db.CalendarFetcher.Calendars[Link] =
            "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//test//EN\r\n" +
            "BEGIN:VEVENT\r\nUID:a@pracc\r\nDTSTART:20261121T180000Z\r\nDTEND:20261121T200000Z\r\nSUMMARY:Scrim vs Tokyo\r\nEND:VEVENT\r\n" +
            "END:VCALENDAR\r\n";

        var feed = await _db.CalendarFeedService().CreateAsync(_owner, _teamId, new SaveCalendarFeedDto
        {
            Name = "Pracc",
            Url = Link,
            EventTypeId = _db.TypeId(_teamId, EventTypePreset.Pracc),
            CreateMatches = true,
            TimeZone = "Europe/Sarajevo"
        });
        Assert.True(feed.Success, feed.ErrorMessage);

        using (var context = _db.CreateContext())
        {
            Assert.Equal(1, await context.TeamEvents.CountAsync(e => e.TeamId == _teamId));
            Assert.Equal(1, await context.Matches.CountAsync(m => m.TeamId == _teamId));
        }
        Assert.Empty(await Bell(_player));
        Assert.Empty(await Bell(_officer));
    }

    [Fact]
    public async Task Deleting_the_account_removes_the_settings_and_the_export_has_them()
    {
        await TurnOff(_player, s => s.Results = false);

        var export = await _db.AccountDataService().ExportAsync(_player);
        Assert.False(export.Data!.NotificationSettings.Results);
        Assert.True(export.Data.NotificationSettings.Lineups);

        Assert.True((await _db.AccountDataService().DeleteAccountAsync(_player)).Success);
        using var context = _db.CreateContext();
        Assert.False(await context.NotificationSettings.AnyAsync(s => s.UserId == _player));
    }

    [Fact]
    public async Task Long_names_are_cut_so_the_notification_always_fits()
    {
        var title = string.Concat(Enumerable.Repeat("🎯é", 40));
        var created = await _db.EventService().CreateEventAsync(_owner, _teamId, NewEvent(Now.AddDays(2), title));
        Assert.True(created.Success, created.ErrorMessage);

        var stored = Assert.Single(await Bell(_player)).Data["title"];
        Assert.True(stored.Length <= 60);
        Assert.EndsWith("…", stored);
        using var context = _db.CreateContext();
        Assert.All(context.Notifications.Select(n => n.Data).ToList(), data => Assert.True(data.Length <= NotificationLimits.MaxDataLength));
    }
}
