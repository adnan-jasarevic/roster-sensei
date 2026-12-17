using RosterSensei.Application.Interfaces;

namespace RosterSensei.Tests.Infrastructure;

// Serves calendar text per link instead of going online, and counts the fetches.
public sealed class FakeCalendarFetcher : ICalendarFetcher
{
    public Dictionary<string, string> Calendars { get; } = new();
    public Dictionary<string, string> Failures { get; } = new();
    public List<string> Fetched { get; } = new();

    public Task<string> FetchAsync(Uri url, CancellationToken cancellationToken = default)
    {
        Fetched.Add(url.AbsoluteUri);
        if (Failures.TryGetValue(url.AbsoluteUri, out var message))
            throw new CalendarReadException(message);
        return Calendars.TryGetValue(url.AbsoluteUri, out var text)
            ? Task.FromResult(text)
            : throw new CalendarReadException("The calendar wasn't found. The link may have been changed or turned off.");
    }
}

// Reversible and easy to spot in the database, so tests can check the link isn't stored as plain text.
public sealed class FakeLinkProtector : ICalendarLinkProtector
{
    public string Protect(string url) => "protected:" + new string(url.Reverse().ToArray());

    public string? Unprotect(string protectedUrl) =>
        protectedUrl.StartsWith("protected:", StringComparison.Ordinal) ? new string(protectedUrl["protected:".Length..].Reverse().ToArray()) : null;
}
