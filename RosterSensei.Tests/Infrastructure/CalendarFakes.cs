using RosterSensei.Application.Interfaces;

namespace RosterSensei.Tests.Infrastructure;

// Serves calendar text per link instead of going online, and counts the fetches. A fetch of a link in Holds
// waits until that hold is released, so a test can see how many run at the same time.
public sealed class FakeCalendarFetcher : ICalendarFetcher
{
    private readonly object _lock = new();
    private int _inFlight;

    public Dictionary<string, string> Calendars { get; } = new();
    public Dictionary<string, string> Failures { get; } = new();
    public List<string> Fetched { get; } = new();
    public Dictionary<string, TaskCompletionSource> Holds { get; } = new();
    public int InFlight { get { lock (_lock) return _inFlight; } }
    public int MaxInFlight { get; private set; }

    public async Task<string> FetchAsync(Uri url, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            Fetched.Add(url.AbsoluteUri);
            MaxInFlight = Math.Max(MaxInFlight, ++_inFlight);
        }
        try
        {
            if (Holds.TryGetValue(url.AbsoluteUri, out var hold))
                await hold.Task.WaitAsync(cancellationToken);
            if (Failures.TryGetValue(url.AbsoluteUri, out var message))
                throw new CalendarReadException(message);
            return Calendars.TryGetValue(url.AbsoluteUri, out var text)
                ? text
                : throw new CalendarReadException("The calendar wasn't found. The link may have been changed or turned off.");
        }
        finally
        {
            lock (_lock) _inFlight--;
        }
    }
}

// Reversible and easy to spot in the database, so tests can check the link isn't stored as plain text.
public sealed class FakeLinkProtector : ICalendarLinkProtector
{
    public string Protect(string url) => "protected:" + new string(url.Reverse().ToArray());

    public string? Unprotect(string protectedUrl) =>
        protectedUrl.StartsWith("protected:", StringComparison.Ordinal) ? new string(protectedUrl["protected:".Length..].Reverse().ToArray()) : null;
}
