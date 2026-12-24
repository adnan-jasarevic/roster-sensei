using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Ical.Net;
using Calendar = Ical.Net.Calendar;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;
using Ical.Net.Evaluation;
using NodaTime;
using RosterSensei.Application.Interfaces;

namespace RosterSensei.Infrastructure.Calendars;

// Reads .ics text with Ical.Net into plain events. Follows the same rules as the browser's reader
// (RosterSensei.Client/src/lib/calendar-file.ts) and writes event ids the same way, so importing a calendar
// from a file and from its link gives the same events.
public sealed partial class IcsCalendarReader : ICalendarReader
{
    // Same limits as an event added by hand.
    private const int MaxTitleLength = 100;
    private const int MaxDescriptionLength = 1000;
    // Only this much of a description is cleaned up: enough for the part that's kept, however long the rest is.
    private const int MaxRawDescriptionLength = 20_000;
    // Every occurrence carries its event's id, so a huge one would fill the memory. File imports refuse these too.
    private const int MaxIdLength = 1000;
    private static readonly TimeSpan MaxEventLength = TimeSpan.FromDays(14);
    // A repeating event with no end is read up to this far ahead.
    private static readonly TimeSpan RepeatHorizon = TimeSpan.FromDays(365);
    // More than a team can hold, and stops a rule like "every minute, forever" from running away.
    private const int MaxOccurrences = 20_000;
    // Ical.Net compares every extra or skipped date with all the others on its line, which takes minutes for a
    // file full of them. This is about 600 dates on one line.
    private const int MaxDateListLength = 10_000;
    private static readonly DateTime Earliest = new(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan DefaultLength = TimeSpan.FromHours(1);

    public IReadOnlyList<CalendarFileEvent> Read(string ics, string timeZone, DateTime now, CancellationToken cancellationToken = default)
    {
        var zone = DateTimeZoneProviders.Tzdb.GetZoneOrNull(timeZone) ?? DateTimeZone.Utc;

        if (HasTooLongDateList(ics))
            throw new CalendarReadException("The events in that calendar couldn't be read: one of them has too many extra or skipped dates.");

        Calendar? calendar;
        try
        {
            calendar = Calendar.Load(ics);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new CalendarReadException("That link didn't give a calendar that can be read.");
        }
        if (calendar == null)
            throw new CalendarReadException("That link didn't give a calendar that can be read.");

        var horizon = now + RepeatHorizon;
        var events = new List<CalendarFileEvent>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        var occurrences = new CalendarOccurrences(value => ToUtc(value, zone), cancellationToken);
        var count = 0;
        try
        {
            foreach (var occurrence in occurrences.Read(calendar))
            {
                var start = ToUtc(occurrence.Period.StartTime, zone);
                // Birthdays without a year start in 1604 in some calendars; those years aren't worth a place.
                if (start < Earliest)
                    continue;
                if (++count > MaxOccurrences)
                    break;
                // Occurrences come out in start order, so everything after this is further ahead still.
                if (start > horizon)
                    break;

                if (occurrence.Source is not CalendarEvent source)
                    continue;
                var read = ToEvent(source, occurrence, start, zone);
                if (read != null && seen.Add(read.SourceId))
                    events.Add(read);
            }
        }
        catch (EvaluationLimitExceededException)
        {
            throw new CalendarReadException(CalendarOccurrences.TooMuchWorkMessage);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not CalendarReadException and not OperationCanceledException)
        {
            throw new CalendarReadException("The events in that calendar couldn't be read.");
        }

        return events;
    }

    private static bool HasTooLongDateList(string ics)
    {
        using var lines = new StringReader(LineFold().Replace(ics, string.Empty));
        while (lines.ReadLine() is { } line)
        {
            if (line.Length > MaxDateListLength
                && (line.StartsWith("RDATE", StringComparison.OrdinalIgnoreCase) || line.StartsWith("EXDATE", StringComparison.OrdinalIgnoreCase)))
                return true;
        }
        return false;
    }

    private static CalendarFileEvent? ToEvent(CalendarEvent source, Occurrence occurrence, DateTime start, DateTimeZone zone)
    {
        if (string.Equals(source.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase))
            return null;
        if (source.Uid?.Length > MaxIdLength)
            return null;

        var startValue = occurrence.Period.StartTime;
        var endValue = occurrence.Period.EffectiveEndTime;
        var end = endValue != null ? ToUtc(endValue, zone) : (DateTime?)null;
        if (end == null || end <= start)
            end = start + (startValue.HasTime ? DefaultLength : TimeSpan.FromDays(1));
        if (end.Value - start > MaxEventLength)
            return null;

        var uid = source.Uid ?? string.Empty;
        var summary = OneLine(source.Summary);
        var notes = CleanDescription(source.Description);
        var location = OneLine(source.Location);
        var description = string.Join("\n\n", new[] { notes, location.Length > 0 ? $"Location: {location}" : "" }.Where(s => s.Length > 0));

        // Which occurrence this is: the RECURRENCE-ID of a changed one, or the start of an unchanged one.
        string? occurrenceId = null;
        if (source.RecurrenceIdentifier?.StartTime is { } recurrenceId)
            occurrenceId = Format(recurrenceId, zone);
        else if (source.RecurrenceRule != null || source.RecurrenceDates.GetAllDates().Any() || source.RecurrenceDates.GetAllPeriods().Any())
            occurrenceId = Format(startValue, zone);

        var id = uid.Length > 0 ? uid : $"no-uid|{summary}|{IsoUtc(start)}";
        return new CalendarFileEvent(
            occurrenceId == null ? id : $"{id}|{occurrenceId}",
            Clip(summary, MaxTitleLength),
            description.Length == 0 ? null : Clip(description, MaxDescriptionLength),
            start,
            end.Value);
    }

    // All-day dates and times without a zone are read in the linker's zone, like the browser reads them in its own.
    private static DateTime ToUtc(CalDateTime value, DateTimeZone zone)
    {
        if (value.HasTime && !value.IsFloating)
        {
            try
            {
                return value.AsUtc;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // A zone name the time zone database doesn't know, such as a Windows zone name.
            }
        }

        var local = LocalDateTime.FromDateTime(value.HasTime ? value.Value : value.Date.ToDateTime(TimeOnly.MinValue));
        return local.InZoneLeniently(zone).ToDateTimeUtc();
    }

    // Written like the browser writes it: a date as 2026-03-03, a time as UTC with milliseconds.
    private static string Format(CalDateTime value, DateTimeZone zone) =>
        value.HasTime
            ? IsoUtc(ToUtc(value, zone))
            : value.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string IsoUtc(DateTime utc) => utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private static string OneLine(string? text) => WhiteSpace().Replace(text ?? string.Empty, " ").Trim();

    // Google keeps descriptions as simple HTML. Keeps the words and line breaks, drops the markup.
    private static string CleanDescription(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return string.Empty;
        if (html.Length > MaxRawDescriptionLength)
            html = html[..MaxRawDescriptionLength];
        var text = LineBreakTag().Replace(html, "\n");
        text = BlockEndTag().Replace(text, "\n");
        string previous;
        do
        {
            previous = text;
            text = AnyTag().Replace(text, string.Empty);
        } while (text != previous);
        text = WebUtility.HtmlDecode(text).Replace('\u00a0', ' ');
        text = SpacesBeforeLineBreak().Replace(text, "\n");
        text = ManyLineBreaks().Replace(text, "\n\n");
        return text.Trim();
    }

    private static string Clip(string text, int max)
    {
        if (text.Length <= max)
            return text;
        var cut = max - 1;
        if (char.IsLowSurrogate(text[cut]))
            cut--;
        return text[..cut].TrimEnd() + "…";
    }

    // A long line goes on after a line break and a space.
    [GeneratedRegex(@"[\r\n]+[ \t]")]
    private static partial Regex LineFold();
    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();
    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreakTag();
    [GeneratedRegex(@"</(p|div|li)>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockEndTag();
    [GeneratedRegex(@"<[^<>]*>")]
    private static partial Regex AnyTag();
    [GeneratedRegex(@"[ \t]+\n")]
    private static partial Regex SpacesBeforeLineBreak();
    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex ManyLineBreaks();
}
