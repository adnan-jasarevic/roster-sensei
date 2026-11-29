using Microsoft.Extensions.Configuration;

namespace RosterSensei.Infrastructure.Services;

// Lifetimes of access and refresh tokens, from Jwt:AccessTokenMinutes and the RefreshTokens section.
public sealed class AuthTokenSettings
{
    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(15);
    public TimeSpan RefreshTokenLifetime { get; init; } = TimeSpan.FromDays(14);

    // A refresh token that was replaced this recently is still accepted once more, without revoking the
    // family: two tabs refreshing at the same moment, or a reply lost on the way back, would otherwise sign
    // the user out everywhere.
    public TimeSpan ReuseGrace { get; init; } = TimeSpan.FromSeconds(30);

    public static AuthTokenSettings From(IConfiguration configuration) => new()
    {
        AccessTokenLifetime = TimeSpan.FromMinutes(configuration.GetValue("Jwt:AccessTokenMinutes", 15)),
        RefreshTokenLifetime = TimeSpan.FromDays(configuration.GetValue("RefreshTokens:Days", 14)),
        ReuseGrace = TimeSpan.FromSeconds(configuration.GetValue("RefreshTokens:ReuseGraceSeconds", 30)),
    };
}
