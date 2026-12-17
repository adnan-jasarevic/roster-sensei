namespace RosterSensei.Domain.Entities;

// Something on the team's calendar: a practice, an official match, a VOD review...
public class TeamEvent
{
    public int Id { get; set; }

    public int TeamId { get; set; }
    public Team Team { get; set; } = null!;

    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }

    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }

    // One of the team's own event types. Removing a type moves its events to the team's "Other" type.
    public int EventTypeId { get; set; }
    public TeamEventType EventType { get; set; } = null!;

    // Set on events copied in from a calendar file: a SHA-256 of the event's id in that file (its UID plus
    // which occurrence it is). Unique per team, so importing the same file again skips what's already here.
    public string? ImportKey { get; set; }

    // Set while the event is kept in sync with a linked calendar. Such an event follows the original and
    // can't be edited here. Removing the link either deletes its events or keeps them as normal events.
    public int? FeedId { get; set; }
    public TeamCalendarFeed? Feed { get; set; }

    // The scheduled match a linked calendar's event added to the Matches page, if it did.
    public int? MatchId { get; set; }
    public Match? Match { get; set; }

    public string CreatedByUserId { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Goes up by one on every edit. An edit sends the version it started from, so a save over
    // someone else's newer changes is refused instead of silently overwriting them.
    public int Version { get; set; }
}
