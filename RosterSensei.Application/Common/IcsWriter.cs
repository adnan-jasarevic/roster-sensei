using System.Globalization;
using System.Text;

namespace RosterSensei.Application.Common;

public sealed record IcsEvent(
    string Uid, string Title, string? Description, DateTime StartUtc, DateTime EndUtc, int Sequence, bool Cancelled);

// Writes a calendar that calendar apps can subscribe to (RFC 5545): UTC times, escaped text, long lines folded.
public static class IcsWriter
{
    // How often apps that honour it should fetch the calendar again. Google and Apple pick their own pace anyway.
    private const string RefreshInterval = "PT1H";

    public static string Write(string calendarName, IEnumerable<IcsEvent> events, DateTime nowUtc)
    {
        var ics = new StringBuilder();
        Line(ics, "BEGIN:VCALENDAR");
        Line(ics, "VERSION:2.0");
        Line(ics, "PRODID:-//Roster Sensei//Team calendar//EN");
        Line(ics, "CALSCALE:GREGORIAN");
        Line(ics, "METHOD:PUBLISH");
        Line(ics, "X-WR-CALNAME:" + Escape(calendarName));
        Line(ics, "NAME:" + Escape(calendarName));
        Line(ics, "REFRESH-INTERVAL;VALUE=DURATION:" + RefreshInterval);
        Line(ics, "X-PUBLISHED-TTL:" + RefreshInterval);

        var stamp = Time(nowUtc);
        foreach (var e in events)
        {
            Line(ics, "BEGIN:VEVENT");
            Line(ics, "UID:" + e.Uid);
            Line(ics, "DTSTAMP:" + stamp);
            Line(ics, "DTSTART:" + Time(e.StartUtc));
            Line(ics, "DTEND:" + Time(e.EndUtc));
            Line(ics, "SEQUENCE:" + e.Sequence.ToString(CultureInfo.InvariantCulture));
            Line(ics, "SUMMARY:" + Escape(e.Title));
            if (!string.IsNullOrWhiteSpace(e.Description))
                Line(ics, "DESCRIPTION:" + Escape(e.Description));
            if (e.Cancelled)
                Line(ics, "STATUS:CANCELLED");
            Line(ics, "END:VEVENT");
        }

        Line(ics, "END:VCALENDAR");
        return ics.ToString();
    }

    private static string Time(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    internal static string Escape(string text) => text
        .Replace("\\", "\\\\")
        .Replace(";", "\\;")
        .Replace(",", "\\,")
        .Replace("\r\n", "\\n")
        .Replace("\n", "\\n")
        .Replace("\r", "\\n");

    // Lines longer than 75 bytes are folded: a line break and a space, never in the middle of a character.
    private static void Line(StringBuilder ics, string line)
    {
        var bytes = 0;
        var limit = 75;
        foreach (var rune in line.EnumerateRunes())
        {
            var size = rune.Utf8SequenceLength;
            if (bytes + size > limit)
            {
                ics.Append("\r\n ");
                bytes = 0;
                // The leading space counts towards the next line's 75.
                limit = 74;
            }
            ics.Append(rune.ToString());
            bytes += size;
        }
        ics.Append("\r\n");
    }
}
