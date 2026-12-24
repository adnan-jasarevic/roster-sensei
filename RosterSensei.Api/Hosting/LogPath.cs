using System.Text.RegularExpressions;

namespace RosterSensei.Api.Hosting;

// A request's path as it may appear in logs and crash reports. Calendar and invite links hold a secret in the
// path that works like a password, so it's left out.
public static partial class LogPath
{
    public static string Of(HttpRequest request) =>
        HideSecrets(request.Path.Value ?? string.Empty)
            .Replace("\r", string.Empty, StringComparison.Ordinal)
            .Replace("\n", string.Empty, StringComparison.Ordinal);

    public static string HideSecrets(string pathOrUrl) => SecretLink().Replace(pathOrUrl, "$1***");

    [GeneratedRegex("(/api/(?:calendar|teams/join)/)[^/?#]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretLink();
}
