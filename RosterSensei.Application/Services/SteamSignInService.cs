using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;

namespace RosterSensei.Application.Services;

public class SteamSignInService : ISteamSignInService
{
    // Comes between the return page and the state in the return URL.
    private const string StateMarker = "?rs_state=";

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

    public Result<SteamSignInStartedDto> Start(StartSteamSignInDto dto, string browserKey, string? linkingUserId = null)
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

        var returnPage = returnUrl.GetLeftPart(UriPartial.Path);
        var returnTo = returnPage + StateMarker + _states.Issue(browserKey, returnPage, linkingUserId);

        return Result<SteamSignInStartedDto>.SuccessResult(new SteamSignInStartedDto
        {
            RedirectUrl = _openId.BuildSignInUrl(returnTo, origin)
        });
    }

    public async Task<Result<string>> CompleteAsync(CompleteSteamSignInDto dto, string? browserKey, CancellationToken cancellationToken = default)
    {
        var verified = await VerifyAsync(dto, browserKey, null, cancellationToken);
        if (!verified.Success)
            return verified;
        var steamId = verified.Data!;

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

    public Task<Result<string>> CompleteLinkAsync(string userId, CompleteSteamSignInDto dto, string? browserKey, CancellationToken cancellationToken = default) =>
        VerifyAsync(dto, browserKey, userId, cancellationToken);

    // Checks Steam's reply and uses the sign-in up. Returns the Steam ID Steam confirmed.
    private async Task<Result<string>> VerifyAsync(CompleteSteamSignInDto dto, string? browserKey, string? linkingUserId, CancellationToken cancellationToken)
    {
        var parameters = dto.Parameters;
        var mode = parameters.GetValueOrDefault("openid.mode");
        if (mode == "cancel")
            return Result<string>.Failure("Steam sign-in was cancelled.");
        if (mode != "id_res")
            return Result<string>.Failure(NotConfirmed);

        // The return URL is part of what Steam signs, so the state read from it can't be swapped.
        var returnTo = parameters.GetValueOrDefault("openid.return_to");
        if (returnTo == null)
            return Result<string>.Failure(NotConfirmed);

        var marker = returnTo.IndexOf(StateMarker, StringComparison.Ordinal);
        if (marker < 0 || browserKey == null)
            return Result<string>.Failure(Expired);

        var ticket = _states.Read(returnTo[(marker + StateMarker.Length)..], browserKey, returnTo[..marker], linkingUserId);
        if (ticket == null)
            return Result<string>.Failure(Expired);

        var steamId = await _openId.VerifyAsync(parameters, cancellationToken);
        if (steamId == null)
            return Result<string>.Failure(NotConfirmed);

        // Two requests with the same reply may both get this far; only one can use it.
        if (!await _states.TryUseAsync(ticket))
            return Result<string>.Failure(Expired);

        return Result<string>.SuccessResult(steamId);
    }
}
