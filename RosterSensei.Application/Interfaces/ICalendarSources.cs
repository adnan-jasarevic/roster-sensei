namespace RosterSensei.Application.Interfaces;

// One event read from a calendar file. SourceId is its UID, plus the occurrence for a repeating event,
// written the same way the browser's reader writes it, so a file and a link to the same calendar match up.
public sealed record CalendarFileEvent(string SourceId, string Title, string? Description, DateTime StartTime, DateTime EndTime);

// A calendar that couldn't be fetched or read. The message is shown to the team as it is, so it never
// holds the link itself.
public class CalendarReadException(string message) : Exception(message);

public interface ICalendarReader
{
    // Every event in an .ics text, repeating ones expanded up to a year after now. All-day events and times
    // without a zone are read in timeZone (IANA). Throws CalendarReadException,
    // also when its repeating events take too long to work out.
    IReadOnlyList<CalendarFileEvent> Read(string ics, string timeZone, DateTime now, CancellationToken cancellationToken = default);
}

public interface ICalendarFetcher
{
    // Downloads a calendar from an https link, refusing private and internal addresses. Throws CalendarReadException.
    Task<string> FetchAsync(Uri url, CancellationToken cancellationToken = default);
}

public interface ICalendarLinkProtector
{
    string Protect(string url);
    // Null when it can't be read back (for example after the encryption keys were lost).
    string? Unprotect(string protectedUrl);
}
