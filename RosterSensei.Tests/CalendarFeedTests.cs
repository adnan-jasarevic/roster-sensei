using System.Net;
using Microsoft.EntityFrameworkCore;
using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Services;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using RosterSensei.Infrastructure.Calendars;
using RosterSensei.Infrastructure.Repositories;
using RosterSensei.Tests.Infrastructure;

namespace RosterSensei.Tests;

public class CalendarFeedTests : IDisposable
{
    private const string Link = "https://scrims.example.com/api/matches/abc123/calendar.ics";

    private readonly TestDatabase _db = new();
    private readonly string _owner;
    private readonly string _officer;
    private readonly string _player;
    private readonly int _teamId;

    // FakeTime starts at Thursday 19 November 2026, 12:00 UTC.
    private DateTime Now => _db.Time.GetUtcNow().UtcDateTime;

    public CalendarFeedTests()
    {
        _owner = _db.AddUser("owner");
        _officer = _db.AddUser("officer");
        _player = _db.AddUser("player");
        _teamId = _db.AddTeam(_owner, (_officer, TeamRole.Officer), (_player, TeamRole.Player));
    }

    public void Dispose() => _db.Dispose();

    private static string Calendar(params string[] events) =>
        "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//test//EN\r\n" + string.Concat(events) + "END:VCALENDAR\r\n";

    private static string Event(string uid, string summary, string start, string end, string extra = "") =>
        $"BEGIN:VEVENT\r\nUID:{uid}\r\nDTSTART:{start}\r\nDTEND:{end}\r\nSUMMARY:{summary}\r\n{extra}END:VEVENT\r\n";

    private void Serve(params string[] events) => _db.CalendarFetcher.Calendars[Link] = Calendar(events);

    private SaveCalendarFeedDto Feed(bool createMatches = false, string? url = Link) => new()
    {
        Name = "Pracc",
        Url = url,
        EventTypeId = _db.TypeId(_teamId, EventTypePreset.Pracc),
        CreateMatches = createMatches,
        TimeZone = "Europe/Sarajevo"
    };

    private List<TeamEvent> StoredEvents()
    {
        using var context = _db.CreateContext();
        return context.TeamEvents.AsNoTracking().Where(e => e.TeamId == _teamId).OrderBy(e => e.StartTime).ToList();
    }

    private List<Match> StoredMatches()
    {
        using var context = _db.CreateContext();
        return context.Matches.AsNoTracking().Where(m => m.TeamId == _teamId).OrderBy(m => m.ScheduledDate).ToList();
    }

    [Fact]
    public async Task Linking_a_calendar_copies_its_events_and_keeps_the_link_encrypted()
    {
        Serve(Event("a@pracc", "Scrim vs Tokyo Ronin", "20261120T180000Z", "20261120T200000Z"),
              Event("b@pracc", "Scrim vs Osaka Oni", "20261101T180000Z", "20261101T200000Z"));

        var created = await _db.CalendarFeedService().CreateAsync(_officer, _teamId, Feed());

        Assert.True(created.Success, created.ErrorMessage);
        Assert.Equal("scrims.example.com", created.Data!.UrlHint);
        Assert.NotNull(created.Data.LastSyncedAt);
        var events = StoredEvents();
        Assert.Equal(["Scrim vs Osaka Oni", "Scrim vs Tokyo Ronin"], events.Select(e => e.Title));
        Assert.All(events, e => Assert.Equal(created.Data.Id, e.FeedId));
        Assert.All(events, e => Assert.Equal(_db.TypeId(_teamId, EventTypePreset.Pracc), e.EventTypeId));

        using var context = _db.CreateContext();
        var stored = context.TeamCalendarFeeds.Single();
        Assert.DoesNotContain("abc123", stored.ProtectedUrl);
        // Nothing the app gets back holds the link.
        var listed = await _db.CalendarFeedService().GetAsync(_player, _teamId);
        Assert.DoesNotContain("abc123", System.Text.Json.JsonSerializer.Serialize(listed.Data));
    }

    [Fact]
    public async Task A_link_says_whether_it_has_upcoming_events()
    {
        Serve();
        var created = await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed());
        Assert.True(created.Success, created.ErrorMessage);
        Assert.NotNull(created.Data!.LastSyncedAt);
        Assert.Null(created.Data.LastError);
        Assert.False(created.Data.HasUpcomingEvents);

        Serve(Event("a@pracc", "Scrim", "20261120T180000Z", "20261120T200000Z"));
        _db.Time.Advance(TimeSpan.FromMinutes(20));
        var synced = await _db.CalendarFeedService().SyncNowAsync(_owner, _teamId, created.Data.Id);
        Assert.True(synced.Data!.HasUpcomingEvents);
        Assert.True((await _db.CalendarFeedService().GetAsync(_player, _teamId)).Data!.Single().HasUpcomingEvents);

        // Played, and gone from the link: it stays on the calendar, but nothing is coming up.
        Serve();
        _db.Time.Advance(TimeSpan.FromDays(2));
        synced = await _db.CalendarFeedService().SyncNowAsync(_owner, _teamId, created.Data.Id);
        Assert.Single(StoredEvents());
        Assert.False(synced.Data!.HasUpcomingEvents);
        Assert.False((await _db.CalendarFeedService().GetAsync(_player, _teamId)).Data!.Single().HasUpcomingEvents);
    }

    [Fact]
    public async Task Players_cannot_link_calendars_but_can_trigger_a_sync()
    {
        Serve(Event("a@pracc", "Scrim", "20261120T180000Z", "20261120T200000Z"));

        var denied = await _db.CalendarFeedService().CreateAsync(_player, _teamId, Feed());
        Assert.Equal(ErrorType.Forbidden, denied.ErrorType);

        await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed());
        _db.Time.Advance(TimeSpan.FromMinutes(20));
        var sync = await _db.CalendarFeedService().SyncDueAsync(_player, _teamId);
        Assert.True(sync.Success, sync.ErrorMessage);

        var outsider = _db.AddUser("outsider");
        Assert.Equal(ErrorType.Forbidden, (await _db.CalendarFeedService().SyncDueAsync(outsider, _teamId)).ErrorType);
    }

    [Fact]
    public async Task A_link_that_cannot_be_read_is_not_saved()
    {
        _db.CalendarFetcher.Failures[Link] = "The calendar wasn't found. The link may have been changed or turned off.";

        var created = await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed());

        Assert.False(created.Success);
        Assert.Contains("wasn't found", created.ErrorMessage);
        Assert.Empty((await _db.CalendarFeedService().GetAsync(_owner, _teamId)).Data!);
    }

    [Theory]
    [InlineData("http://scrims.example.com/cal.ics")]
    [InlineData("https://user:pass@scrims.example.com/cal.ics")]
    [InlineData("https://scrims.example.com:8443/cal.ics")]
    [InlineData("https://127.0.0.1/cal.ics")]
    [InlineData("ftp://scrims.example.com/cal.ics")]
    [InlineData("not a link")]
    public async Task Links_that_are_not_plain_https_are_refused(string url)
    {
        var created = await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed(url: url));

        Assert.False(created.Success);
        Assert.Equal(CalendarLinks.InvalidMessage, created.ErrorMessage);
        Assert.Empty(_db.CalendarFetcher.Fetched);
    }

    [Fact]
    public void Webcal_links_are_read_over_https()
    {
        Assert.True(CalendarLinks.TryNormalize("webcal://calendar.google.com/calendar/ical/x/private-y/basic.ics", out var url));
        Assert.Equal("https", url.Scheme);
    }

    [Fact]
    public async Task A_sync_runs_only_when_the_last_one_is_older_than_15_minutes()
    {
        Serve(Event("a@pracc", "Scrim", "20261120T180000Z", "20261120T200000Z"));
        await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed());
        Assert.Single(_db.CalendarFetcher.Fetched);

        _db.Time.Advance(TimeSpan.FromMinutes(10));
        await _db.CalendarFeedService().SyncDueAsync(_player, _teamId);
        Assert.Single(_db.CalendarFetcher.Fetched);

        _db.Time.Advance(TimeSpan.FromMinutes(6));
        await _db.CalendarFeedService().SyncDueAsync(_player, _teamId);
        await _db.CalendarFeedService().SyncDueAsync(_officer, _teamId);
        Assert.Equal(2, _db.CalendarFetcher.Fetched.Count);
    }

    [Fact]
    public async Task Only_one_of_two_racing_requests_claims_a_sync()
    {
        Serve(Event("a@pracc", "Scrim", "20261120T180000Z", "20261120T200000Z"));
        var feed = await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed());
        var due = Now;

        Assert.True(await new CalendarFeedRepository(_db.CreateContext()).TryClaimAsync(feed.Data!.Id, due.AddMinutes(1), due.AddMinutes(1)));
        Assert.False(await new CalendarFeedRepository(_db.CreateContext()).TryClaimAsync(feed.Data.Id, due.AddMinutes(1), due.AddMinutes(1)));
    }

    [Fact]
    public async Task Moved_added_and_cancelled_events_follow_the_link_and_past_ones_stay()
    {
        Serve(Event("past@pracc", "Old scrim", "20261101T180000Z", "20261101T200000Z"),
              Event("moved@pracc", "Scrim", "20261120T180000Z", "20261120T200000Z"),
              Event("cancelled@pracc", "Scrim", "20261121T180000Z", "20261121T200000Z"));
        await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed());
        var movedVersion = StoredEvents().Single(e => e.StartTime.Day == 20).Version;

        // The past scrim and the cancelled one are no longer in the link; one moved, one is new.
        Serve(Event("moved@pracc", "Scrim (moved)", "20261122T190000Z", "20261122T210000Z"),
              Event("new@pracc", "New scrim", "20261123T180000Z", "20261123T200000Z"));
        _db.Time.Advance(TimeSpan.FromMinutes(16));
        var sync = await _db.CalendarFeedService().SyncDueAsync(_player, _teamId);

        Assert.True(sync.Data!.Changed);
        var events = StoredEvents();
        Assert.Equal(["Old scrim", "Scrim (moved)", "New scrim"], events.Select(e => e.Title));
        var moved = events[1];
        Assert.Equal(new DateTime(2026, 11, 22, 19, 0, 0, DateTimeKind.Utc), moved.StartTime);
        // An editor open on the old times must reload instead of saving them back.
        Assert.Equal(movedVersion + 1, moved.Version);

        _db.Time.Advance(TimeSpan.FromMinutes(16));
        Assert.False((await _db.CalendarFeedService().SyncDueAsync(_player, _teamId)).Data!.Changed);
    }

    [Fact]
    public async Task Synced_events_cannot_be_edited_or_deleted_by_hand()
    {
        Serve(Event("a@pracc", "Scrim", "20261120T180000Z", "20261120T200000Z"));
        await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed());
        var stored = StoredEvents().Single();

        var edit = await _db.EventService().UpdateEventAsync(_owner, _teamId, stored.Id, new SaveTeamEventDto
        {
            Title = "Renamed", StartTime = stored.StartTime, EndTime = stored.EndTime, EventTypeId = stored.EventTypeId, Version = stored.Version
        });
        var delete = await _db.EventService().DeleteEventAsync(_owner, _teamId, stored.Id);

        Assert.Contains("linked calendar", edit.ErrorMessage);
        Assert.Contains("linked calendar", delete.ErrorMessage);
        Assert.Equal("Scrim", StoredEvents().Single().Title);
    }

    [Fact]
    public async Task Upcoming_events_add_scheduled_scrims_that_follow_them()
    {
        Serve(Event("old@pracc", "Scrim vs Ancient", "20261001T180000Z", "20261001T200000Z"),
              Event("recent@pracc", "Scrim vs Recent", "20261115T180000Z", "20261115T200000Z"),
              Event("next@pracc", "Scrim vs Tokyo Ronin", "20261120T180000Z", "20261120T200000Z"),
              Event("later@pracc", "Scrim vs Osaka Oni", "20261125T180000Z", "20261125T200000Z"));
        await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed(createMatches: true));

        // Older than a week: no match, so history doesn't fill the Matches page.
        var matches = StoredMatches();
        Assert.Equal(["Recent", "Tokyo Ronin", "Osaka Oni"], matches.Select(m => m.OpponentName));
        Assert.All(matches, m => Assert.Equal(MatchStatus.Scheduled, m.Status));
        Assert.All(matches, m => Assert.Equal(MatchKind.Scrim, m.Type));
        Assert.Equal(matches.Select(m => (int?)m.Id).Order(), StoredEvents().Where(e => e.MatchId != null).Select(e => e.MatchId).Order());

        // Tokyo moves, Osaka is cancelled.
        Serve(Event("old@pracc", "Scrim vs Ancient", "20261001T180000Z", "20261001T200000Z"),
              Event("recent@pracc", "Scrim vs Recent", "20261115T180000Z", "20261115T200000Z"),
              Event("next@pracc", "Scrim vs Tokyo Ronin", "20261121T180000Z", "20261121T200000Z"));
        _db.Time.Advance(TimeSpan.FromMinutes(16));
        await _db.CalendarFeedService().SyncDueAsync(_player, _teamId);

        matches = StoredMatches();
        Assert.Equal(new DateTime(2026, 11, 21, 18, 0, 0, DateTimeKind.Utc), matches.Single(m => m.OpponentName == "Tokyo Ronin").ScheduledDate);
        var osaka = matches.Single(m => m.OpponentName == "Osaka Oni");
        Assert.Equal(MatchStatus.Cancelled, osaka.Status);
        Assert.Equal(CalendarFeedRepository.CancelledNote, osaka.Notes);
    }

    [Fact]
    public async Task A_renamed_event_renames_the_opponent_unless_it_was_edited_by_hand()
    {
        Serve(Event("a@pracc", "Scrim vs TBD", "20261120T180000Z", "20261120T200000Z"),
              Event("b@pracc", "Scrim vs TBA", "20261121T180000Z", "20261121T200000Z"),
              Event("c@pracc", "Scrim vs Unknown", "20261122T180000Z", "20261122T200000Z"));
        await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed(createMatches: true));
        using (var context = _db.CreateContext())
        {
            context.Matches.Single(m => m.OpponentName == "TBA").OpponentName = "Our own name";
            var played = context.Matches.Single(m => m.OpponentName == "Unknown");
            played.Status = MatchStatus.Finished;
            context.SaveChanges();
        }
        var before = StoredMatches();

        Serve(Event("a@pracc", "Scrim vs Osaka Oni", "20261120T180000Z", "20261120T200000Z"),
              Event("b@pracc", "Scrim vs Kyoto Kitsune", "20261121T180000Z", "20261121T200000Z"),
              Event("c@pracc", "Scrim vs Nagoya", "20261122T180000Z", "20261122T200000Z"));
        _db.Time.Advance(TimeSpan.FromMinutes(16));
        Assert.True((await _db.CalendarFeedService().SyncDueAsync(_player, _teamId)).Data!.Changed);

        var after = StoredMatches();
        Assert.Equal(["Osaka Oni", "Our own name", "Unknown"], after.Select(m => m.OpponentName));
        // An edit that was open during the sync is refused, instead of putting the old name back.
        Assert.Equal(before[0].Version + 1, after[0].Version);
        Assert.Equal(before[1].Version, after[1].Version);
    }

    [Fact]
    public async Task A_played_match_is_not_moved_by_the_sync()
    {
        Serve(Event("next@pracc", "Scrim vs Tokyo", "20261120T180000Z", "20261120T200000Z"));
        await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed(createMatches: true));
        using (var context = _db.CreateContext())
        {
            var match = context.Matches.Single();
            match.Status = MatchStatus.Finished;
            match.OurScore = 13;
            match.OpponentScore = 7;
            context.SaveChanges();
        }

        Serve(Event("next@pracc", "Scrim vs Tokyo", "20261121T180000Z", "20261121T200000Z"));
        _db.Time.Advance(TimeSpan.FromMinutes(16));
        await _db.CalendarFeedService().SyncDueAsync(_player, _teamId);

        var played = StoredMatches().Single();
        Assert.Equal(MatchStatus.Finished, played.Status);
        Assert.Equal(new DateTime(2026, 11, 20, 18, 0, 0, DateTimeKind.Utc), played.ScheduledDate);
    }

    [Fact]
    public async Task Changing_the_type_moves_the_events_and_removing_the_type_moves_the_link_to_Other()
    {
        Serve(Event("a@pracc", "Scrim", "20261120T180000Z", "20261120T200000Z"));
        var feed = (await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed())).Data!;
        var theory = _db.TypeId(_teamId, EventTypePreset.Theory);

        var update = await _db.CalendarFeedService().UpdateAsync(_owner, _teamId, feed.Id, new SaveCalendarFeedDto { Name = "Scrims", EventTypeId = theory, TimeZone = "UTC" });
        Assert.True(update.Success, update.ErrorMessage);
        Assert.Equal(theory, StoredEvents().Single().EventTypeId);

        await _db.EventTypeService().DeleteAsync(_owner, _teamId, theory);
        var other = _db.TypeId(_teamId, EventTypePreset.Other);
        Assert.Equal(other, (await _db.CalendarFeedService().GetAsync(_owner, _teamId)).Data!.Single().EventTypeId);
        Assert.Equal(other, StoredEvents().Single().EventTypeId);
    }

    [Fact]
    public async Task Unlinking_keeps_or_removes_the_events()
    {
        Serve(Event("a@pracc", "Scrim", "20261120T180000Z", "20261120T200000Z"));
        var first = (await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed())).Data!;

        Assert.True((await _db.CalendarFeedService().DeleteAsync(_owner, _teamId, first.Id, keepEvents: true)).Success);
        var kept = StoredEvents().Single();
        Assert.Null(kept.FeedId);
        // Now a normal event.
        Assert.True((await _db.EventService().DeleteEventAsync(_owner, _teamId, kept.Id)).Success);

        var second = (await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed())).Data!;
        Assert.Single(StoredEvents());
        Assert.True((await _db.CalendarFeedService().DeleteAsync(_owner, _teamId, second.Id, keepEvents: false)).Success);
        Assert.Empty(StoredEvents());
    }

    [Fact]
    public async Task A_failing_link_keeps_its_events_and_says_why()
    {
        Serve(Event("a@pracc", "Scrim", "20261120T180000Z", "20261120T200000Z"));
        await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed());
        _db.CalendarFetcher.Failures[Link] = "The calendar took too long to answer. Try again later.";

        _db.Time.Advance(TimeSpan.FromMinutes(16));
        await _db.CalendarFeedService().SyncDueAsync(_player, _teamId);

        Assert.Single(StoredEvents());
        Assert.Equal("The calendar took too long to answer. Try again later.", (await _db.CalendarFeedService().GetAsync(_owner, _teamId)).Data!.Single().LastError);
    }

    [Fact]
    public async Task A_calendar_with_a_rule_that_never_matches_is_not_linked_and_says_why()
    {
        Serve(Event("a@pracc", "Scrim", "20261120T180000Z", "20261120T200000Z", "RRULE:FREQ=SECONDLY;BYMONTH=2;BYMONTHDAY=30\r\n"));

        var result = await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed());

        Assert.False(result.Success);
        Assert.StartsWith("That calendar's repeating events take too long to work out.", result.ErrorMessage);
    }

    [Fact]
    public async Task A_team_can_link_at_most_five_calendars()
    {
        Serve(Event("a@pracc", "Scrim", "20261120T180000Z", "20261120T200000Z"));
        for (var i = 0; i < TeamLimits.MaxCalendarFeeds; i++)
            Assert.True((await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed())).Success);

        var sixth = await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed());
        Assert.False(sixth.Success);
    }

    [Fact]
    public async Task A_one_time_import_from_a_link_matches_the_same_file_read_in_the_browser()
    {
        Serve(Event("a@google", "Pracc", "20261120T180000Z", "20261120T200000Z"),
              Event("b@google", "Theory", "20261121T180000Z", "20261121T200000Z"));
        // The browser already imported the file once; its ids look the same.
        await _db.CalendarImportService().ImportAsync(_owner, _teamId, new ImportCalendarEventsDto
        {
            Events = [new ImportedCalendarEventDto { SourceId = "a@google", Title = "Pracc", StartTime = new DateTime(2026, 11, 20, 18, 0, 0, DateTimeKind.Utc), EndTime = new DateTime(2026, 11, 20, 20, 0, 0, DateTimeKind.Utc) }]
        });

        var result = await _db.CalendarFeedService().ImportLinkAsync(_owner, _teamId, new ImportCalendarLinkDto { Url = Link, TimeZone = "UTC" });

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(1, result.Data!.Added);
        Assert.Equal(1, result.Data.AlreadyThere);
        Assert.All(StoredEvents(), e => Assert.Null(e.FeedId));
        Assert.Equal(ErrorType.Forbidden, (await _db.CalendarFeedService().ImportLinkAsync(_player, _teamId, new ImportCalendarLinkDto { Url = Link })).ErrorType);
    }

    [Fact]
    public async Task Deleting_a_team_with_a_linked_calendar_works()
    {
        Serve(Event("a@pracc", "Scrim vs X", "20261120T180000Z", "20261120T200000Z"));
        await _db.CalendarFeedService().CreateAsync(_owner, _teamId, Feed(createMatches: true));

        var deleted = await _db.TeamService().DeleteTeamAsync(_teamId, _owner);

        Assert.True(deleted.Success, deleted.ErrorMessage);
        using var context = _db.CreateContext();
        Assert.Empty(context.TeamCalendarFeeds);
    }

    [Theory]
    [InlineData("Scrim vs Tokyo Ronin", "Tokyo Ronin")]
    [InlineData("PRACC vs. Osaka Oni", "Osaka Oni")]
    [InlineData("Team A VS Team B", "Team B")]
    [InlineData("Scrim", "Scrim")]
    [InlineData("", "Unknown opponent")]
    public void The_opponent_comes_from_the_title(string title, string opponent) =>
        Assert.Equal(opponent, CalendarFeedService.OpponentFrom(title));

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("104.16.0.1", true)]
    [InlineData("2606:4700::1111", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("172.31.255.255", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("::ffff:127.0.0.1", false)]
    [InlineData("::ffff:10.0.0.1", false)]
    [InlineData("2001:db8::1", false)]
    public void Only_public_addresses_are_fetched(string address, bool allowed) =>
        Assert.Equal(allowed, CalendarFetcher.IsPublic(IPAddress.Parse(address)));

    [Theory]
    [InlineData("https://localhost/calendar.ics")]
    [InlineData("https://127.0.0.1/calendar.ics")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    public async Task The_fetcher_refuses_to_connect_to_private_addresses(string url)
    {
        var fetcher = new CalendarFetcher(new SingleClientFactory());

        var refused = await Assert.ThrowsAsync<Application.Interfaces.CalendarReadException>(() => fetcher.FetchAsync(new Uri(url)));

        Assert.Equal("That link points to an address that isn't allowed.", refused.Message);
    }

    [Fact]
    public async Task At_most_two_calendars_are_read_at_the_same_time()
    {
        var fetcher = _db.CalendarFetcher;
        var links = Enumerable.Range(1, 3).Select(i => $"https://scrims.example.com/team{i}/calendar.ics").ToList();
        foreach (var link in links)
        {
            fetcher.Calendars[link] = Calendar(Event("a@pracc", "Scrim", "20261120T180000Z", "20261120T200000Z"));
            fetcher.Holds[link] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        // Started one after another, so only one import is ever writing to the test database.
        var imports = new List<Task<Result<CalendarImportResultDto>>>();
        foreach (var link in links)
        {
            imports.Add(_db.CalendarFeedService().ImportLinkAsync(_owner, _teamId, new ImportCalendarLinkDto { Url = link, TimeZone = "UTC" }));
            await WaitUntil(() => fetcher.InFlight == Math.Min(imports.Count, 2));
        }
        await Task.Delay(300);
        // Two are being read; the third waits its turn instead of starting.
        Assert.Equal(2, fetcher.InFlight);
        Assert.Equal(links.Take(2), fetcher.Fetched);

        for (var i = 0; i < links.Count; i++)
        {
            fetcher.Holds[links[i]].SetResult();
            var result = await imports[i];
            Assert.True(result.Success, result.ErrorMessage);
            // The first one done lets the third one start.
            if (i == 0)
                await WaitUntil(() => fetcher.Fetched.Count == 3);
        }

        Assert.Equal(2, fetcher.MaxInFlight);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline)
            await Task.Delay(20);
        Assert.True(condition());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_fetcher_refuses_calendars_over_1_MB(bool sendsLength)
    {
        var body = "BEGIN:VCALENDAR\r\n" + new string('x', CalendarFetcher.MaxBytes) + "\r\nEND:VCALENDAR\r\n";
        var fetcher = new CalendarFetcher(new ServingClientFactory(body, sendsLength));

        var refused = await Assert.ThrowsAsync<Application.Interfaces.CalendarReadException>(() =>
            fetcher.FetchAsync(new Uri("https://scrims.example.com/calendar.ics")));

        Assert.StartsWith("That calendar is bigger than 1 MB.", refused.Message);
    }

    [Fact]
    public async Task The_fetcher_reads_a_calendar_under_1_MB()
    {
        var body = Calendar(Event("a@pracc", "Scrim", "20261120T180000Z", "20261120T200000Z"));
        var fetcher = new CalendarFetcher(new ServingClientFactory(body, sendsLength: true));

        Assert.Equal(body, await fetcher.FetchAsync(new Uri("https://scrims.example.com/calendar.ics")));
    }

    private sealed class SingleClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(CalendarFetcher.CreateHandler()) { Timeout = TimeSpan.FromSeconds(10) };
    }

    // Answers every request with the given body, with or without a Content-Length, without going online.
    private sealed class ServingClientFactory(string body, bool sendsLength) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new ServingHandler(body, sendsLength));

        private sealed class ServingHandler(string body, bool sendsLength) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var bytes = System.Text.Encoding.UTF8.GetBytes(body);
                HttpContent content = sendsLength
                    ? new ByteArrayContent(bytes)
                    : new StreamContent(new UnknownLengthStream(bytes));
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
            }
        }

        // A stream that can't report its length, like a chunked download.
        private sealed class UnknownLengthStream(byte[] bytes) : MemoryStream(bytes)
        {
            public override bool CanSeek => false;
        }
    }
}
