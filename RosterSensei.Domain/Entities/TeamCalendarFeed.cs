namespace RosterSensei.Domain.Entities;

// Another calendar a team keeps in sync with its own, through the calendar's private link (.ics), such as
// a Pracc.com match calendar or a Google Calendar's secret address. The link is re-read when the team opens
// its calendar, at most every few minutes, and the events copied from it follow the original.
public class TeamCalendarFeed
{
    public int Id { get; set; }

    public int TeamId { get; set; }
    public Team Team { get; set; } = null!;

    public string Name { get; set; } = string.Empty;

    // The link works like a password (anyone with it can read the calendar), so it's stored encrypted with
    // Data Protection and never sent back to the app. UrlHint is the host, to tell links apart.
    public string ProtectedUrl { get; set; } = string.Empty;
    public string UrlHint { get; set; } = string.Empty;

    // The type the copied events get. Removing that type moves the link to "Other" along with its events.
    public int EventTypeId { get; set; }
    public TeamEventType EventType { get; set; } = null!;

    // Also add each upcoming event as a scheduled scrim on the Matches page.
    public bool CreateMatches { get; set; }

    // IANA time zone of whoever linked it. All-day events and times without a zone are read in it.
    public string TimeZone { get; set; } = "UTC";

    public string CreatedByUserId { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // When a sync last started; claiming a sync moves it forward, so only one request syncs a link at a time.
    public DateTime? LastAttemptAt { get; set; }
    public DateTime? LastSyncedAt { get; set; }
    // Why the last sync failed, in words for the team. Null after a good sync.
    public string? LastError { get; set; }
}
