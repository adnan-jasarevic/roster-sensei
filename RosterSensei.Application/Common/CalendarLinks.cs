using System.Security.Cryptography;
using System.Text;

namespace RosterSensei.Application.Common;

public static class CalendarLinks
{
    public const int MaxLength = 2000;

    // Accepts https:// and webcal:// (what Google and Pracc hand out for "subscribe") links on the normal
    // https port, without a user name or password in them.
    public static bool TryNormalize(string? input, out Uri url)
    {
        url = null!;
        var text = input?.Trim() ?? string.Empty;
        if (text.Length == 0 || text.Length > MaxLength)
            return false;
        if (text.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase))
            text = "https://" + text["webcal://".Length..];

        if (!Uri.TryCreate(text, UriKind.Absolute, out var parsed)
            || parsed.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(parsed.UserInfo)
            || !parsed.IsDefaultPort
            || parsed.HostNameType is not (UriHostNameType.Dns))
            return false;

        url = parsed;
        return true;
    }

    public const string InvalidMessage =
        "That doesn't look like a calendar link. Paste the full https:// (or webcal://) address of the calendar.";
}

public static class CalendarImportKeys
{
    // The key a one-time import stores, the same for a file read in the browser and for a link read here.
    public static string ForImport(string sourceId) => Hash(sourceId);

    // A linked calendar's events get keys of their own, so the same event imported once and synced by a link
    // are two different rows.
    public static string ForFeed(int feedId, string sourceId) => Hash($"feed:{feedId}|{sourceId}");

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
