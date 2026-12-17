using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using RosterSensei.Application.Interfaces;

namespace RosterSensei.Infrastructure.Calendars;

// Calendar links are encrypted with the app's Data Protection keys, which live in the database.
public sealed class CalendarLinkProtector : ICalendarLinkProtector
{
    private readonly IDataProtector _protector;

    public CalendarLinkProtector(IDataProtectionProvider provider)
    {
        _protector = provider.CreateProtector("RosterSensei.CalendarFeedUrl.v1");
    }

    public string Protect(string url) => _protector.Protect(url);

    public string? Unprotect(string protectedUrl)
    {
        try
        {
            return _protector.Unprotect(protectedUrl);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
