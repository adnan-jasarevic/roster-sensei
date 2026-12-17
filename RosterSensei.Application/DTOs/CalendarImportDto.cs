namespace RosterSensei.Application.DTOs;

// One batch of events read from a calendar file (.ics) in the browser. A big file is sent in several batches.
public class ImportCalendarEventsDto
{
    public List<ImportedCalendarEventDto> Events { get; set; } = [];
}

public class ImportedCalendarEventDto
{
    // Which event this is in the file: its UID plus, for a repeating event, the start of this occurrence.
    // Stored hashed, so the same file imported again doesn't add the same events twice.
    public string SourceId { get; set; } = string.Empty;
    public string? Title { get; set; }
    public string? Description { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
}

public class CalendarImportResultDto
{
    // New events saved from this batch.
    public int Added { get; set; }
    // Events in this batch the team already had from an earlier import.
    public int AlreadyThere { get; set; }
    // The type the events were saved under: the team's "Imported" type, or "Other" when the team has no room
    // for another type.
    public int EventTypeId { get; set; }
    public string EventTypeName { get; set; } = string.Empty;
}
