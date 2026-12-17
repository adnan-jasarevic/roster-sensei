namespace RosterSensei.Application.Common;

// How much one team can store. Far above what a real team uses (two scrims a day for about three years),
// but low enough that one team can't fill the database for everyone else.
public static class TeamLimits
{
    public const int MaxMatches = 2_000;
    public const int MaxEvents = 5_000;
    public const int MaxOffDays = 1_000;
    // Plenty for a calendar legend, and keeps the event form's type picker usable.
    public const int MaxEventTypes = 30;
    // Linked calendars kept in sync. Each one is fetched from outside, so keep it to a handful.
    public const int MaxCalendarFeeds = 5;

    public static readonly string MatchesFull =
        $"This team has reached the limit of {MaxMatches:N0} matches.";
    public static readonly string EventsFull =
        $"This team has reached the limit of {MaxEvents:N0} calendar events. Delete old ones to add more.";
    public static readonly string OffDaysFull =
        $"This team has reached the limit of {MaxOffDays:N0} off days. Unmark old ones to add more.";
}
