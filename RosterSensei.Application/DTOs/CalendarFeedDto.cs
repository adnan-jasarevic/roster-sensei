namespace RosterSensei.Application.DTOs;

// A linked calendar as the app sees it. The link itself is never sent back, only its host.
public class CalendarFeedDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string UrlHint { get; set; } = string.Empty;
    public int EventTypeId { get; set; }
    public bool CreateMatches { get; set; }
    public DateTime? LastSyncedAt { get; set; }
    public string? LastError { get; set; }
    // Some calendars, such as Pracc.com's, only list what's coming up, so a working link can be empty.
    public bool HasUpcomingEvents { get; set; }
}

public class SaveCalendarFeedDto
{
    public string Name { get; set; } = string.Empty;
    // Required when linking; leave empty when editing to keep the current link.
    public string? Url { get; set; }
    public int EventTypeId { get; set; }
    public bool CreateMatches { get; set; }
    // The browser's IANA time zone, for all-day events.
    public string TimeZone { get; set; } = "UTC";
}

public class ImportCalendarLinkDto
{
    public string Url { get; set; } = string.Empty;
    public string TimeZone { get; set; } = "UTC";
}

public class CalendarSyncResultDto
{
    // Something on the calendar changed, so the app reloads it.
    public bool Changed { get; set; }
}
