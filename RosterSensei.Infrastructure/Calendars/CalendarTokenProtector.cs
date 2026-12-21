using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using RosterSensei.Application.Interfaces;

namespace RosterSensei.Infrastructure.Calendars;

// The token of a player's calendar link is kept encrypted with the app's Data Protection keys, so the
// Account page can show the link again while a copy of the database alone can't be used to read calendars.
public sealed class CalendarTokenProtector : ICalendarTokenProtector
{
    private readonly IDataProtector _protector;

    public CalendarTokenProtector(IDataProtectionProvider provider)
    {
        _protector = provider.CreateProtector("RosterSensei.CalendarSubscriptionToken.v1");
    }

    public string Protect(string token) => _protector.Protect(token);

    public string? Unprotect(string protectedToken)
    {
        try
        {
            return _protector.Unprotect(protectedToken);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
