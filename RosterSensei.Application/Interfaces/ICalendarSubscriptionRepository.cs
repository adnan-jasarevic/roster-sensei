using RosterSensei.Domain.Entities;

namespace RosterSensei.Application.Interfaces;

public interface ICalendarSubscriptionRepository
{
    Task<CalendarSubscription?> GetAsync(string userId, CancellationToken cancellationToken = default);

    // Creates the user's link, or replaces it. Returns false when the user doesn't exist (or deleted their account).
    Task<bool> SaveAsync(string userId, string tokenHash, string protectedToken, DateTime now);

    Task DeleteAsync(string userId);

    // The user a link belongs to, or null when no account that still exists has that link.
    Task<string?> FindUserIdAsync(string tokenHash, CancellationToken cancellationToken = default);

    // What goes in the user's calendar: the teams they are in, with their events and matches in [from, to).
    Task<SubscriptionCalendarData> GetCalendarAsync(string userId, DateTime from, DateTime to, CancellationToken cancellationToken = default);
}

public sealed record SubscriptionCalendarData(
    IReadOnlyList<SubscriptionTeam> Teams,
    IReadOnlyList<SubscriptionEvent> Events,
    IReadOnlyList<SubscriptionMatch> Matches,
    IReadOnlyList<SubscriptionOffDay> OffDays);

// HasRecordedMatchType: the calendar only shows a team's matches while it has the Recorded Match type.
public sealed record SubscriptionTeam(int Id, string Name, bool HasRecordedMatchType);

public sealed record SubscriptionEvent(
    int Id, int TeamId, string Title, string? Description, DateTime StartTime, DateTime EndTime,
    string TypeName, EventTypePreset? TypePreset, int Version);

public sealed record SubscriptionMatch(
    int Id, int TeamId, string OpponentName, string? Tournament, DateTime ScheduledDate, MatchKind Type,
    string? FinalScore, int Version);

public sealed record SubscriptionOffDay(int TeamId, DateTime StartTime, DateTime EndTime);
