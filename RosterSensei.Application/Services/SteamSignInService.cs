using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;

namespace RosterSensei.Application.Services;

public class SteamSignInService : ISteamSignInService
{
    public const string StateParameter = "rs_state";

    private const string Expired = "This Steam sign-in expired or was already used. Please sign in through Steam again.";
    private const string NotConfirmed = "Steam couldn't confirm this sign-in. Please try again.";

    private readonly ISteamUserAccounts _accounts;
    private readonly ISteamOpenIdVerifier _openId;
    private readonly ISteamProfileProvider _profiles;
    private readonly ISteamSignInStateStore _states;
    private readonly SteamSignInSettings _settings;
    private readonly TimeProvider _time;

    public SteamSignInService(
        ISteamUserAccounts accounts,
        ISteamOpenIdVerifier openId,
        ISteamProfileProvider profiles,
        ISteamSignInStateStore states,
        SteamSignInSettings settings,
        TimeProvider time)
    {
        _accounts = accounts;
        _openId = openId;
        _profiles = profiles;
        _states = states;
        _settings = settings;
        _time = time;
    }

    public async Task<Result<SteamSignInStartedDto>> StartAsync(StartSteamSignInDto dto, string browserKey)
    {
        if (!Uri.TryCreate(dto.ReturnUrl, UriKind.Absolute, out var returnUrl)
            || (returnUrl.Scheme != Uri.UriSchemeHttps && returnUrl.Scheme != Uri.UriSchemeHttp)
            || !string.IsNullOrEmpty(returnUrl.Fragment)
            || !string.IsNullOrEmpty(returnUrl.UserInfo))
            return Result<SteamSignInStartedDto>.Failure("The return URL is not valid.");

        // Only our own frontend may receive the sign-in reply.
        var origin = returnUrl.GetLeftPart(UriPartial.Authority);
        if (!_settings.AllowedOrigins.Contains(origin))
            return Result<SteamSignInStartedDto>.Failure("Steam sign-in can't return to this site.");

        var baseUrl = returnUrl.GetLeftPart(UriPartial.Path);
        var issued = await _states.IssueAsync(browserKey, s => $"{baseUrl}?{StateParameter}={s}");
        if (issued == null)
            return Result<SteamSignInStartedDto>.Failure("Too many Steam sign-ins are in progress. Try again in a few minutes.");

        return Result<SteamSignInStartedDto>.SuccessResult(new SteamSignInStartedDto
        {
            RedirectUrl = _openId.BuildSignInUrl(issued.ReturnTo, origin)
        });
    }

    public async Task<Result<string>> CompleteAsync(CompleteSteamSignInDto dto, string? browserKey, CancellationToken cancellationToken = default)
    {
        var parameters = dto.Parameters;
        var mode = parameters.GetValueOrDefault("openid.mode");
        if (mode == "cancel")
            return Result<string>.Failure("Steam sign-in was cancelled.");
        if (mode != "id_res")
            return Result<string>.Failure(NotConfirmed);

        // The return URL is part of what Steam signs, so the state read from it can't be swapped.
        var returnTo = parameters.GetValueOrDefault("openid.return_to");
        if (returnTo == null || !Uri.TryCreate(returnTo, UriKind.Absolute, out var returnUri))
            return Result<string>.Failure(NotConfirmed);

        var state = ReadState(returnUri.Query);
        // Consumed before talking to Steam, so two requests with the same reply can't both get through.
        if (state == null || browserKey == null || !await _states.TryConsumeAsync(state, browserKey, returnTo))
            return Result<string>.Failure(Expired);

        var steamId = await _openId.VerifyAsync(parameters, cancellationToken);
        if (steamId == null)
            return Result<string>.Failure(NotConfirmed);

        // From here on the one-time sign-in is used up, so the account is made even if the browser goes away.
        var userId = await _accounts.FindBySteamIdAsync(steamId);
        if (userId != null)
            return Result<string>.SuccessResult(userId);

        // First sign-in: the Steam name is worth one lookup, so the account starts with it as its display
        // name. If Steam doesn't answer, the account starts as "Player" and the background refresh fills the
        // Steam name and avatar in later.
        var profiles = await _profiles.GetProfilesAsync([steamId], CancellationToken.None);
        var profile = profiles.GetValueOrDefault(steamId);
        var now = _time.GetUtcNow().UtcDateTime;
        var nextRefresh = profile == null ? now : now + SteamProfileRefresh.Interval;

        return Result<string>.SuccessResult(await _accounts.CreateAsync(steamId, profile, nextRefresh));
    }

    private static string? ReadState(string query)
    {
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split('=', 2);
            if (pair.Length == 2 && pair[0] == StateParameter)
                return Uri.UnescapeDataString(pair[1]);
        }
        return null;
    }
}
