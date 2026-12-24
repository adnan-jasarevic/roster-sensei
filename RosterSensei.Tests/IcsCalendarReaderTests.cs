using RosterSensei.Application.Interfaces;
using RosterSensei.Infrastructure.Calendars;

namespace RosterSensei.Tests;

// The same calendar as the browser test (RosterSensei.Client/e2e/calendar-import.spec.ts), which checks the
// browser's reader gives these very ids and times. Both must agree, so a file and a link match up.
public class IcsCalendarReaderTests
{
    private const string Sarajevo = """
        BEGIN:VTIMEZONE
        TZID:Europe/Sarajevo
        BEGIN:DAYLIGHT
        TZOFFSETFROM:+0100
        TZOFFSETTO:+0200
        TZNAME:CEST
        DTSTART:19700329T020000
        RRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU
        END:DAYLIGHT
        BEGIN:STANDARD
        TZOFFSETFROM:+0200
        TZOFFSETTO:+0100
        TZNAME:CET
        DTSTART:19701025T030000
        RRULE:FREQ=YEARLY;BYMONTH=10;BYDAY=-1SU
        END:STANDARD
        END:VTIMEZONE
        """;

    private static readonly string TeamCalendar = $"""
        BEGIN:VCALENDAR
        VERSION:2.0
        X-WR-CALNAME:Team
        {Sarajevo}
        BEGIN:VEVENT
        DTSTART;TZID=Europe/Sarajevo:20261019T200000
        DTEND;TZID=Europe/Sarajevo:20261019T220000
        RRULE:FREQ=WEEKLY;COUNT=5;BYDAY=MO
        EXDATE;TZID=Europe/Sarajevo:20261102T200000
        UID:pracc@google.com
        SUMMARY:Pracc vs Tokyo
        END:VEVENT
        BEGIN:VEVENT
        DTSTART;TZID=Europe/Sarajevo:20261110T190000
        DTEND;TZID=Europe/Sarajevo:20261110T210000
        RECURRENCE-ID;TZID=Europe/Sarajevo:20261109T200000
        UID:pracc@google.com
        SUMMARY:Pracc vs Tokyo (moved)
        END:VEVENT
        BEGIN:VEVENT
        DTSTART:20261112T170000Z
        DTEND:20261112T183000Z
        UID:vod@google.com
        SUMMARY:VOD review
        DESCRIPTION:Watch <b>Mirage</b> CT side<br>Bring notes
        LOCATION:Discord
        END:VEVENT
        BEGIN:VEVENT
        DTSTART;VALUE=DATE:20261001
        DTEND;VALUE=DATE:20261101
        UID:long@google.com
        SUMMARY:Season break
        END:VEVENT
        BEGIN:VEVENT
        DTSTART;VALUE=DATE:20261205
        DTEND;VALUE=DATE:20261206
        UID:bootcamp@google.com
        SUMMARY:Bootcamp
        END:VEVENT
        BEGIN:VEVENT
        DTSTART;TZID=America/New_York:20261210T120000
        DTEND;TZID=America/New_York:20261210T130000
        UID:nyc@google.com
        SUMMARY:No zone description
        END:VEVENT
        BEGIN:VEVENT
        DTSTART:20261211T120000Z
        DTEND:20261211T130000Z
        UID:gone@google.com
        STATUS:CANCELLED
        SUMMARY:Cancelled
        END:VEVENT
        END:VCALENDAR
        """.Replace("\n", "\r\n");

    private static IReadOnlyList<CalendarFileEvent> Read(string ics, string zone = "Europe/Sarajevo") =>
        new IcsCalendarReader().Read(ics, zone, new DateTime(2026, 11, 11, 9, 0, 0, DateTimeKind.Utc));

    [Fact]
    public void Repeating_events_moved_and_skipped_weeks_and_time_zones_read_like_the_browser()
    {
        var events = Read(TeamCalendar);

        Assert.Equal(
            [
                ("pracc@google.com|2026-10-19T18:00:00.000Z", "Pracc vs Tokyo", "2026-10-19T18:00:00Z"),
                ("pracc@google.com|2026-10-26T19:00:00.000Z", "Pracc vs Tokyo", "2026-10-26T19:00:00Z"),
                ("pracc@google.com|2026-11-09T19:00:00.000Z", "Pracc vs Tokyo (moved)", "2026-11-10T18:00:00Z"),
                ("vod@google.com", "VOD review", "2026-11-12T17:00:00Z"),
                ("pracc@google.com|2026-11-16T19:00:00.000Z", "Pracc vs Tokyo", "2026-11-16T19:00:00Z"),
                // All-day: midnight in the linker's zone.
                ("bootcamp@google.com", "Bootcamp", "2026-12-04T23:00:00Z"),
                // A zone the file names but doesn't describe.
                ("nyc@google.com", "No zone description", "2026-12-10T17:00:00Z"),
            ],
            events.Select(e => (e.SourceId, e.Title, e.StartTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"))));
        Assert.Equal("Watch Mirage CT side\nBring notes\n\nLocation: Discord", events.Single(e => e.Title == "VOD review").Description);
        Assert.Equal(new DateTime(2026, 11, 12, 18, 30, 0, DateTimeKind.Utc), events.Single(e => e.Title == "VOD review").EndTime);
    }

    [Fact]
    public void A_repeating_event_without_an_end_stops_a_year_ahead()
    {
        var events = Read("""
            BEGIN:VCALENDAR
            BEGIN:VEVENT
            DTSTART:20261111T180000Z
            DTEND:20261111T190000Z
            RRULE:FREQ=DAILY
            UID:daily
            SUMMARY:Aim
            END:VEVENT
            END:VCALENDAR
            """.Replace("\n", "\r\n"));

        Assert.InRange(events.Count, 365, 366);
        Assert.True(events[^1].StartTime <= new DateTime(2027, 11, 11, 9, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public void Long_titles_are_cut_to_the_event_limit_and_markup_is_dropped()
    {
        var events = Read($"""
            BEGIN:VCALENDAR
            BEGIN:VEVENT
            DTSTART:20261111T180000Z
            UID:x
            SUMMARY:{new string('a', 150)}
            DESCRIPTION:Hi <scr<b>ipt>x &lt;3
            END:VEVENT
            END:VCALENDAR
            """.Replace("\n", "\r\n"));

        var e = Assert.Single(events);
        Assert.Equal(100, e.Title.Length);
        Assert.Equal("Hi x <3", e.Description);
        // No end: an hour.
        Assert.Equal(TimeSpan.FromHours(1), e.EndTime - e.StartTime);
    }

    [Fact]
    public void Text_that_is_not_a_calendar_is_refused()
    {
        Assert.Throws<CalendarReadException>(() => Read("<html>Sign in</html>"));
    }

    private static string Repeating(string start, params string[] lines) =>
        $"BEGIN:VEVENT\r\nUID:{Guid.NewGuid()}\r\nDTSTART{start}\r\nSUMMARY:Aim\r\n{string.Join("\r\n", lines)}\r\nEND:VEVENT\r\n";

    private static string Calendar(params IEnumerable<string> events) => $"BEGIN:VCALENDAR\r\n{string.Concat(events)}END:VCALENDAR\r\n";

    // The limits stop these within seconds; without them they run for hours. The wait is long so a slow machine
    // still passes.
    private static async Task<string> RefusedAsync(string ics)
    {
        var read = Task.Run(() => Read(ics));
        return (await Assert.ThrowsAsync<CalendarReadException>(() => read.WaitAsync(TimeSpan.FromSeconds(60)))).Message;
    }

    private static string[] Starts(string ics) => Read(ics).Select(e => e.StartTime.ToString("yyyy-MM-dd HH:mm")).ToArray();

    [Theory]
    [InlineData("SECONDLY")]
    [InlineData("MINUTELY")]
    public async Task A_rule_that_never_matches_is_refused(string frequency)
    {
        var rule = $"RRULE:FREQ={frequency};BYMONTH=2;BYMONTHDAY=30";

        Assert.Contains("take too long", await RefusedAsync(Calendar(Repeating(":20260101T000000Z", rule))));
        Assert.Contains("take too long", await RefusedAsync(Calendar(Enumerable.Range(0, 5000).Select(_ => Repeating(":20260101T000000Z", rule)))));
    }

    [Fact]
    public async Task The_time_limit_is_for_the_whole_file()
    {
        // Every rule on its own finds its only date in time, just before giving up.
        var rule = "RRULE:FREQ=SECONDLY;BYMONTHDAY=2;BYHOUR=2;UNTIL=20260102T020000Z";

        Assert.Contains("take too long", await RefusedAsync(Calendar(Enumerable.Range(0, 5000).Select(_ => Repeating(":20260101T000000Z", rule)))));
    }

    [Theory]
    // Every date is taken out again, so there's never one to stop at.
    [InlineData(":20260101T000000Z", "RRULE:FREQ=SECONDLY", "EXRULE:FREQ=SECONDLY")]
    // Billions of dates before the first one that's read.
    [InlineData(":00010101T000000Z", "RRULE:FREQ=SECONDLY")]
    public async Task Reading_stops_when_it_is_cancelled(string start, params string[] lines)
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        var read = Task.Run(() => new IcsCalendarReader().Read(Calendar(Repeating(start, lines)), "UTC", new DateTime(2026, 11, 11, 9, 0, 0, DateTimeKind.Utc), cancel.Token));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read.WaitAsync(TimeSpan.FromSeconds(60)));
    }

    [Fact]
    public async Task A_rule_that_looks_at_millions_of_dates_per_step_is_refused()
    {
        var all = string.Join(",", Enumerable.Range(0, 60));
        var rule = $"RRULE:FREQ=YEARLY;BYDAY=MO,TU,WE,TH,FR,SA,SU;BYHOUR=1,2,3,4,5;BYMINUTE={all};BYSECOND={all};BYSETPOS=-1";

        Assert.Contains("take too long", await RefusedAsync(Calendar(Repeating(":20260101T000000Z", rule))));
    }

    [Fact]
    public async Task Tens_of_thousands_of_skipped_dates_on_one_line_are_refused()
    {
        var dates = string.Join("\r\n ,", Enumerable.Range(0, 50_000).Select(i => new DateTime(2026, 1, 1).AddDays(i).ToString("yyyyMMdd")));

        Assert.Contains("too many extra or skipped dates", await RefusedAsync(Calendar(Repeating(":20260101T000000Z", "RRULE:FREQ=DAILY", $"EXDATE;VALUE=DATE:{dates}"))));
    }

    [Fact]
    public void A_dense_rule_that_started_long_ago_stops_at_the_limit()
    {
        Assert.Equal(20_000, Read(Calendar(Repeating(":19950101T000000Z", "RRULE:FREQ=SECONDLY"))).Count);
    }

    [Fact]
    public void An_event_with_a_huge_id_is_skipped()
    {
        var huge = Repeating(":20261102T180000Z", "RRULE:FREQ=MINUTELY").Replace("UID:", "UID:" + new string('x', 1001));

        var read = Assert.Single(Read(Calendar(huge, Repeating(":20261102T180000Z", "RRULE:FREQ=DAILY;COUNT=1"))));
        Assert.True(read.SourceId.Length < 1000);
    }

    [Fact]
    public void Normal_repeating_events_still_read()
    {
        Assert.Equal(["2026-11-02 18:00", "2026-11-09 18:00"],
            Starts(Calendar(Repeating(":20261102T180000Z", "RRULE:FREQ=WEEKLY;UNTIL=20261115T000000Z"))));
        Assert.Equal(["2026-10-30 18:00", "2026-11-27 18:00", "2026-12-25 18:00"],
            Starts(Calendar(Repeating(":20261030T180000Z", "RRULE:FREQ=MONTHLY;BYDAY=-1FR;COUNT=3"))));
        Assert.Equal(["2020-02-29 18:00", "2024-02-29 18:00"],
            Starts(Calendar(Repeating(":20200229T180000Z", "RRULE:FREQ=YEARLY"))));
        // Every day since 2010, up to a year from now.
        var daily = Starts(Calendar(Repeating(":20100101T180000Z", "RRULE:FREQ=DAILY")));
        Assert.Equal((new DateTime(2027, 11, 10) - new DateTime(2010, 1, 1)).Days + 1, daily.Length);
        Assert.Equal("2027-11-10 18:00", daily[^1]);
    }

    [Fact]
    public void Several_rules_extra_dates_and_skipped_dates_go_together()
    {
        Assert.Equal(["2026-11-02 18:00", "2026-11-04 18:00", "2026-11-05 20:00", "2026-11-11 18:00", "2026-11-16 18:00"],
            Starts(Calendar(Repeating(":20261102T180000Z",
                "RRULE:FREQ=WEEKLY;BYDAY=MO;COUNT=4",
                "RRULE:FREQ=WEEKLY;BYDAY=WE;COUNT=3",
                "RDATE:20261105T200000Z",
                "EXDATE:20261109T180000Z",
                "EXDATE;VALUE=DATE:20261118,20261123"))));
        Assert.Equal(["2026-11-03 18:00", "2026-11-05 18:00"],
            Starts(Calendar(Repeating(":20261102T180000Z", "RRULE:FREQ=DAILY;COUNT=4", "EXRULE:FREQ=DAILY;INTERVAL=2"))));
    }
}
