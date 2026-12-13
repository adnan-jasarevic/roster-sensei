using System.Security.Cryptography;
using System.Text;

namespace RosterSensei.Application.Common;

// The secret part of an invite link: 32 random bytes as URL-safe base64 (43 characters), so it can't be guessed.
// Only its SHA-256 hash is stored.
public static class InviteToken
{
    public const int Length = 43;

    public static string New() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static bool IsWellFormed(string? token) =>
        token is { Length: Length } && token.All(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_');

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
}
