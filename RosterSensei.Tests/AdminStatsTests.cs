using Microsoft.EntityFrameworkCore;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Services;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using RosterSensei.Infrastructure.Persistence;
using RosterSensei.Infrastructure.Repositories;
using RosterSensei.Tests.Infrastructure;

namespace RosterSensei.Tests;

// The totals on the admin's stats page.
public class AdminStatsTests : IDisposable
{
    private readonly TestDatabase _db = new();

    // FakeTime starts at Thursday 19 November 2026, 12:00 UTC.
    private DateTime Now => _db.Time.GetUtcNow().UtcDateTime;

    public void Dispose() => _db.Dispose();

    private Task<AdminStatsDto> StatsAsync() =>
        new AdminStatsService(new AdminStatsRepository(_db.CreateContext()), _db.Time).GetAsync();

    private void Change(Action<AppDbContext> change)
    {
        using var context = _db.CreateContext();
        change(context);
        context.SaveChanges();
    }

    private void AddUser(string name, DateTime? createdAt, DateTime? deletedAt = null)
    {
        _db.AddUser(name);
        Change(db =>
        {
            var user = db.Users.Single(u => u.Id == name);
            user.CreatedAt = createdAt;
            user.DeletedAt = deletedAt;
        });
    }

    private int AddTeam(string name)
    {
        AddUser(name, Now);
        return _db.AddTeam(name);
    }

    private TeamEvent Event(int teamId, DateTime createdAt, int? feedId = null) => new()
    {
        TeamId = teamId, Title = "Practice", StartTime = Now, EndTime = Now.AddHours(2), CreatedAt = createdAt,
        EventTypeId = _db.TypeId(teamId, EventTypePreset.Pracc), FeedId = feedId, CreatedByUserId = "someone"
    };

    private Match Match(int teamId, DateTime? createdAt) => new()
    {
        TeamId = teamId, OpponentName = "Kyoto", ScheduledDate = Now, Type = MatchKind.Scrim, CreatedAt = createdAt
    };

    [Fact]
    public async Task An_empty_app_has_twelve_weeks_of_zeros()
    {
        var stats = await StatsAsync();

        Assert.Equal(0, stats.Accounts + stats.AccountsWithoutDate + stats.Teams + stats.ActiveTeams30Days + stats.Demos);
        Assert.Equal(84, stats.SignUps.Count);
        Assert.Equal(new DateOnly(2026, 11, 19), stats.SignUps[^1].Date);
        Assert.Equal(stats.SignUps[^1].Date.AddDays(-83), stats.SignUps[0].Date);
        Assert.All(stats.SignUps, d => Assert.Equal(0, d.Count));
    }

    [Fact]
    public async Task Sign_ups_are_counted_per_UTC_day()
    {
        AddUser("a", new DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc));
        AddUser("b", new DateTime(2026, 11, 18, 23, 59, 59, DateTimeKind.Utc));
        AddUser("c", new DateTime(2026, 11, 18, 0, 0, 0, DateTimeKind.Utc));
        AddUser("first day", Now.Date.AddDays(-83));
        AddUser("too old", Now.Date.AddDays(-83).AddSeconds(-1));
        AddUser("unknown", null);

        var stats = await StatsAsync();

        Assert.Equal(6, stats.Accounts);
        Assert.Equal(1, stats.AccountsWithoutDate);
        Assert.Equal([1, 2], [stats.SignUps[^1].Count, stats.SignUps[^2].Count]);
        Assert.Equal(1, stats.SignUps[0].Count);
        Assert.Equal(4, stats.SignUps.Sum(d => d.Count));
    }

    [Fact]
    public async Task A_deleted_account_leaves_the_total_but_stays_in_the_sign_ups()
    {
        AddUser("gone", Now.AddDays(-3), deletedAt: Now);

        var stats = await StatsAsync();

        Assert.Equal(0, stats.Accounts);
        Assert.Equal(1, stats.SignUps.Sum(d => d.Count));
    }

    [Fact]
    public async Task A_new_event_match_demo_or_availability_makes_a_team_active()
    {
        int withEvent = AddTeam("event"), withMatch = AddTeam("match"), withDemo = AddTeam("demo");
        AddTeam("availability");
        AddTeam("quiet");
        Change(db =>
        {
            db.TeamEvents.Add(Event(withEvent, Now.AddDays(-1)));
            db.Matches.Add(Match(withMatch, Now.AddDays(-1)));
            var old = Match(withDemo, createdAt: null);
            old.DemoImports.Add(new MatchDemoImport { TeamId = withDemo, MapOrder = 1, MapName = "Mirage", Fingerprint = new string('a', 64), ImportedByUserId = "demo", ImportedAt = Now.AddDays(-1) });
            db.Matches.Add(old);
            db.UserAvailabilities.Add(new UserAvailability { UserId = "availability", TimeZone = "Europe/Sarajevo", UpdatedAt = Now.AddDays(-1) });
        });

        var stats = await StatsAsync();

        Assert.Equal(5, stats.Teams);
        Assert.Equal(4, stats.ActiveTeams7Days);
        Assert.Equal(4, stats.ActiveTeams30Days);
        Assert.Equal((1, 1), (stats.Demos, stats.Demos30Days));
    }

    [Fact]
    public async Task Activity_counts_for_7_and_30_days()
    {
        int week = AddTeam("week"), month = AddTeam("month"), older = AddTeam("older");
        Change(db => db.Matches.AddRange(
            Match(week, Now.AddDays(-7)), Match(month, Now.AddDays(-30)), Match(older, Now.AddDays(-30).AddSeconds(-1))));

        var stats = await StatsAsync();

        Assert.Equal(1, stats.ActiveTeams7Days);
        Assert.Equal(2, stats.ActiveTeams30Days);
    }

    [Fact]
    public async Task What_a_linked_calendar_adds_on_its_own_does_not_make_a_team_active()
    {
        const string link = "https://scrims.example.com/calendar.ics";
        var team = AddTeam("owner");
        _db.CalendarFetcher.Calendars[link] =
            "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//test//EN\r\nBEGIN:VEVENT\r\nUID:a\r\nDTSTART:20261120T180000Z\r\nDTEND:20261120T200000Z\r\nSUMMARY:Scrim vs Tokyo\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        var created = await _db.CalendarFeedService().CreateAsync("owner", team, new SaveCalendarFeedDto
        {
            Name = "Pracc", Url = link, EventTypeId = _db.TypeId(team, EventTypePreset.Pracc), CreateMatches = true, TimeZone = "Europe/Sarajevo"
        });
        Assert.True(created.Success);
        using (var context = _db.CreateContext())
            Assert.Equal((1, 1), (await context.TeamEvents.CountAsync(), await context.Matches.CountAsync()));

        Assert.Equal(0, (await StatsAsync()).ActiveTeams30Days);
    }

    [Fact]
    public async Task Changing_a_single_date_counts_as_an_availability_change()
    {
        AddUser("player", Now);
        var date = DateOnly.FromDateTime(Now).AddDays(1);
        var dto = new SaveAvailabilityOverrideDto { TimeZone = "Europe/Sarajevo", Slots = AvailabilitySlots.EmptyDay };
        var old = Now.AddDays(-60);
        Change(db => db.UserAvailabilities.Add(new UserAvailability { UserId = "player", TimeZone = "Europe/Sarajevo", UpdatedAt = old }));

        Assert.True((await _db.AvailabilityService().SaveOverrideAsync("player", date, dto)).Success);
        Assert.NotEqual(old, UpdatedAt());

        Change(db => db.UserAvailabilities.Single().UpdatedAt = old);
        Assert.True((await _db.AvailabilityService().DeleteOverrideAsync("player", date)).Success);
        Assert.NotEqual(old, UpdatedAt());

        DateTime UpdatedAt()
        {
            using var context = _db.CreateContext();
            return context.UserAvailabilities.Single().UpdatedAt;
        }
    }
}
