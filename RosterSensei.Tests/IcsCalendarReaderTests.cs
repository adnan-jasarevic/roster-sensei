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
}
