namespace RosterSensei.Api.Auth;

// The refresh token lives in an HttpOnly, Secure cookie that is only sent to /api/Auth (refresh and logout),
// so page scripts can't read it and no other request carries it. SameSite comes from
// RefreshTokens:CookieSameSite: Strict when the frontend and the API share a site, None when they don't
// (Development: http://localhost:5173 calling https://localhost:7185).
public sealed class RefreshTokenCookie
{
    public const string Name = "rs_refresh";
    public const string PathSuffix = "/api/Auth";

    public SameSiteMode SameSite { get; }

    private readonly HashSet<string> _allowedOrigins;

    public RefreshTokenCookie(IConfiguration configuration)
    {
        SameSite = ParseSameSite(configuration["RefreshTokens:CookieSameSite"]);
        _allowedOrigins = (configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
            .Select(o => o.Trim().TrimEnd('/'))
            .Where(o => o.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    // Against cross-site request forgery: a browser always sends Origin on a cross-origin POST, so a request
    // from a page that isn't one of our frontends is refused. Requests without Origin don't come from another
    // site's page (same-origin GETs, or tools like curl that hold no cookie of the user's).
    public bool IsAllowedOrigin(HttpRequest request)
    {
        var origin = request.Headers.Origin.ToString().TrimEnd('/');
        return origin.Length == 0
            || _allowedOrigins.Contains(origin)
            || string.Equals(origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase);
    }

    // Unknown values are refused at startup rather than quietly falling back to something weaker.
    public static SameSiteMode ParseSameSite(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" or "strict" => SameSiteMode.Strict,
        "lax" => SameSiteMode.Lax,
        "none" => SameSiteMode.None,
        _ => throw new InvalidOperationException($"RefreshTokens:CookieSameSite must be Strict, Lax or None, not '{value}'.")
    };

    public string? Read(HttpRequest request) =>
        request.Cookies.TryGetValue(Name, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

    public void Write(HttpResponse response, string token, DateTime expiresAt) =>
        response.Cookies.Append(Name, token, Options(response.HttpContext, expiresAt));

    public void Delete(HttpResponse response) =>
        response.Cookies.Delete(Name, Options(response.HttpContext, null));

    private CookieOptions Options(HttpContext context, DateTime? expiresAt) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSite,
        // Under the API's path base, if it's hosted below the site root.
        Path = context.Request.PathBase.Add(PathSuffix).Value,
        Expires = expiresAt.HasValue ? new DateTimeOffset(expiresAt.Value, TimeSpan.Zero) : null,
        IsEssential = true
    };
}
