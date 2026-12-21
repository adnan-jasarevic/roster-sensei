using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

public interface ICalendarSubscriptionService
{
    Task<Result<CalendarSubscriptionDto>> GetAsync(string userId, CancellationToken cancellationToken = default);

    // Makes a new link. An old one stops working.
    Task<Result<CalendarSubscriptionDto>> ResetAsync(string userId);

    Task<Result<string>> TurnOffAsync(string userId);

    // The .ics text for a link, or null when the link isn't (or is no longer) anyone's.
    Task<string?> GetCalendarAsync(string token, CancellationToken cancellationToken = default);
}

public interface ICalendarTokenProtector
{
    string Protect(string token);
    // Null when it can't be read back (for example after the encryption keys were lost).
    string? Unprotect(string protectedToken);
}
