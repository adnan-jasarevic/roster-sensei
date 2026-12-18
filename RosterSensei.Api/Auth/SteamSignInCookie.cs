using System.Security.Cryptography;
using RosterSensei.Infrastructure.Repositories;

namespace RosterSensei.Api.Auth;

// Ties a Steam sign-in to the browser that started it. Starting a sign-in sets a random key in this cookie, and
// the state in the return URL only opens with that key, so a Steam reply can only be finished by the same browser.
// That stops someone from sending a victim a link that signs the victim into the attacker's account.
// Same settings as the refresh cookie: HttpOnly, Secure, only sent to /api/Auth.
public sealed class SteamSignInCookie
{
    public const string Name = "rs_steam_signin";

    private readonly RefreshTokenCookie _refreshCookie;
    private readonly TimeProvider _time;

    public SteamSignInCookie(RefreshTokenCookie refreshCookie, TimeProvider time)
    {
        _refreshCookie = refreshCookie;
        _time = time;
    }

    // Makes a new key and sets it in the cookie. Each new sign-in replaces the last one's key, so only the
    // latest sign-in started in this browser can finish.
    public string Issue(HttpResponse response)
    {
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var expires = _time.GetUtcNow() + SteamSignInStateStore.Lifetime;
        response.Cookies.Append(Name, key, Options(response.HttpContext, expires));
        return key;
    }

    public string? Read(HttpRequest request) =>
        request.Cookies.TryGetValue(Name, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

    public void Delete(HttpResponse response) =>
        response.Cookies.Delete(Name, Options(response.HttpContext, null));

    private CookieOptions Options(HttpContext context, DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = _refreshCookie.SameSite,
        Path = context.Request.PathBase.Add(RefreshTokenCookie.PathSuffix).Value,
        Expires = expires,
        IsEssential = true
    };
}
