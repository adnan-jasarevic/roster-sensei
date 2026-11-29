using RosterSensei.Domain.Entities;

namespace RosterSensei.Application.Common;

// When players are reminded to fill in their availability, and how notifications are kept.
public static class AvailabilityReminders
{
    // The weekly reminder for the coming week goes out from Friday noon, in each player's own time zone,
    // until the week starts on Monday.
    public const DayOfWeek WeeklyReminderDay = DayOfWeek.Friday;
    public static readonly TimeSpan WeeklyReminderTime = TimeSpan.FromHours(12);

    // A team's managers can remind the players of one week at most this often.
    public static readonly TimeSpan NudgeCooldown = TimeSpan.FromHours(12);

    // Read or dismissed notifications are deleted after this long, and every notification after the longer one.
    public static readonly TimeSpan KeepRead = TimeSpan.FromDays(30);
    public static readonly TimeSpan KeepAny = TimeSpan.FromDays(90);

    // How far ahead a manager can remind players about.
    public const int MaxDaysAhead = 366;

    // Keys that make each reminder exist once per player, team and week.
    public static string WeeklyKey(int teamId, DateOnly weekStart) => $"availability-reminder:{teamId}:{weekStart:yyyy-MM-dd}";
    public static string NudgeKey(int teamId, DateOnly weekStart) => $"availability-nudge:{teamId}:{weekStart:yyyy-MM-dd}";

    public static DateOnly MondayOf(DateOnly date) => date.AddDays(-AvailabilitySlots.DayIndex(date.DayOfWeek));

    // The week a weekly reminder is due for at this local time, or null outside the reminder window.
    public static DateOnly? DueWeek(DateTime localNow)
    {
        var thisMonday = MondayOf(DateOnly.FromDateTime(localNow));
        var windowStart = thisMonday.AddDays(AvailabilitySlots.DayIndex(WeeklyReminderDay)).ToDateTime(TimeOnly.FromTimeSpan(WeeklyReminderTime));
        return localNow >= windowStart ? thisMonday.AddDays(7) : null;
    }

    // Whether the user has said anything about the week: a usual week with free time, or any changed day in it.
    // A changed day counts even when it is all busy, because that is an answer too.
    public static bool HasFilledIn(UserAvailability? availability, DateOnly weekStart)
    {
        if (availability == null)
            return false;
        if (availability.WeeklySlots.Contains(AvailabilitySlots.Free))
            return true;
        var weekEnd = weekStart.AddDays(7);
        return availability.Overrides.Any(o => o.Date >= weekStart && o.Date < weekEnd);
    }
}
