using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Api.Auth;
using RosterSensei.Api.Middleware;
using RosterSensei.Api.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace RosterSensei.Api.Controllers;

// Signing in (through Steam or with a password), linking Steam to an account, and the session. Signing in
// and refresh return a short-lived access token in the body and set the refresh token as an HttpOnly cookie
// (see RefreshTokenCookie). Everything that sets or reads a cookie lives here, under /api/Auth, the only
// path the cookies are sent to.
[Route("api/[controller]")]
public class AuthController : ApiControllerBase
{
    private const string ForbiddenOrigin = "This origin may not sign in.";

    private readonly IAuthService _authService;
    private readonly ISteamSignInService _steamSignIn;
    private readonly IAccountService _accountService;
    private readonly RefreshTokenCookie _cookie;
    private readonly SteamSignInCookie _steamCookie;

    public AuthController(IAuthService authService, ISteamSignInService steamSignIn, IAccountService accountService,
        RefreshTokenCookie cookie, SteamSignInCookie steamCookie)
    {
        _authService = authService;
        _steamSignIn = steamSignIn;
        _accountService = accountService;
        _cookie = cookie;
        _steamCookie = steamCookie;
    }

    // Makes an account that signs in with a password, and signs it in straight away.
    [HttpPost("register")]
    [EnableRateLimiting(RateLimits.Register)]
    public async Task<IActionResult> Register([FromBody] RegisterDto dto)
    {
        if (!_cookie.IsAllowedOrigin(Request))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = ForbiddenOrigin });

        var result = await _authService.RegisterAsync(dto);
        return result.Success ? SessionResult(result.Data!) : ToActionResult(result);
    }

    [HttpPost("login")]
    [EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> Login([FromBody] LoginDto dto)
    {
        if (!_cookie.IsAllowedOrigin(Request))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = ForbiddenOrigin });

        var result = await _authService.LoginAsync(dto);
        return result.Status switch
        {
            LoginStatus.Success => SessionResult(result.Session!),
            LoginStatus.LockedOut => LockedOut(result),
            _ => Unauthorized(new { message = "Wrong name, email or password." })
        };
    }

    // Ends every session of the user and starts a new one for this device, so the old password signs nobody in.
    // A wrong current password is a 400, not a 401: the user is still signed in.
    [HttpPost("password")]
    [Authorize]
    [EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordDto dto)
    {
        if (!_cookie.IsAllowedOrigin(Request))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "This origin may not use the session." });

        var result = await _authService.ChangePasswordAsync(UserId, dto);
        return result.Status switch
        {
            LoginStatus.Success => SessionResult(result.Session!),
            LoginStatus.LockedOut => LockedOut(result),
            _ => BadRequest(new { message = "Your current password is wrong." })
        };
    }

    // Step 1 of signing in: returns the Steam page to send the browser to. Steam sends the user back to
    // returnUrl, whose origin must be one of Cors:AllowedOrigins.
    [HttpPost("steam")]
    [EnableRateLimiting(RateLimits.SignIn)]
    public IActionResult StartSteamSignIn([FromBody] StartSteamSignInDto dto)
    {
        if (!_cookie.IsAllowedOrigin(Request))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = ForbiddenOrigin });

        var browserKey = _steamCookie.Issue(Response);
        return ToActionResult(_steamSignIn.Start(dto, browserKey));
    }

    // Step 2: checks Steam's reply and signs in, making the account on the first sign-in.
    // Not cancelled when the browser goes away: the one-time sign-in is already used up by then.
    [HttpPost("steam/complete")]
    [EnableRateLimiting(RateLimits.SignIn)]
    public async Task<IActionResult> CompleteSteamSignIn([FromBody] CompleteSteamSignInDto dto)
    {
        if (!_cookie.IsAllowedOrigin(Request))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = ForbiddenOrigin });

        var browserKey = _steamCookie.Read(Request);
        _steamCookie.Delete(Response);

        var result = await _steamSignIn.CompleteAsync(dto, browserKey);
        if (!result.Success)
            return ToActionResult(result);

        var session = await _authService.StartSessionAsync(result.Data!);
        if (session == null)
            return Unauthorized(new { message = "This account no longer exists. Please sign in again." });

        return SessionResult(session);
    }

    // Linking Steam to the signed-in account, so it can also sign in through Steam and the team sees its Steam
    // name and avatar. The same two steps as signing in, with the same browser cookie, but the state is tied
    // to this user, so a reply for signing in can't link and someone else's link can't be finished here.
    [HttpPost("steam/link")]
    [Authorize]
    [EnableRateLimiting(RateLimits.SignIn)]
    public IActionResult StartSteamLink([FromBody] StartSteamSignInDto dto)
    {
        if (!_cookie.IsAllowedOrigin(Request))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = ForbiddenOrigin });

        var browserKey = _steamCookie.Issue(Response);
        return ToActionResult(_steamSignIn.Start(dto, browserKey, UserId));
    }

    // Not cancelled when the browser goes away: the one-time sign-in is already used up by then.
    [HttpPost("steam/link/complete")]
    [Authorize]
    [EnableRateLimiting(RateLimits.SignIn)]
    public async Task<IActionResult> CompleteSteamLink([FromBody] CompleteSteamSignInDto dto)
    {
        if (!_cookie.IsAllowedOrigin(Request))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = ForbiddenOrigin });

        var browserKey = _steamCookie.Read(Request);
        _steamCookie.Delete(Response);

        var verified = await _steamSignIn.CompleteLinkAsync(UserId, dto, browserKey);
        if (!verified.Success)
            return ToActionResult(verified);

        return ToActionResult(await _accountService.LinkSteamAsync(UserId, verified.Data!));
    }

    // Swaps the refresh cookie for a new access token and a new refresh cookie.
    [HttpPost("refresh")]
    [EnableRateLimiting(RateLimits.Refresh)]
    public async Task<IActionResult> Refresh()
    {
        if (!_cookie.IsAllowedOrigin(Request))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "This origin may not use the session." });

        var token = _cookie.Read(Request);
        var session = token == null ? null : await _authService.RefreshAsync(token);
        if (session == null)
        {
            _cookie.Delete(Response);
            return Unauthorized(new { message = "Your session has ended. Please log in again." });
        }

        return SessionResult(session);
    }

    // Ends the session on the server too: the refresh token and every token of its login stop working.
    // Works without an access token, which may have expired already.
    [HttpPost("logout")]
    [EnableRateLimiting(RateLimits.Refresh)]
    public async Task<IActionResult> Logout()
    {
        if (!_cookie.IsAllowedOrigin(Request))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "This origin may not use the session." });

        var token = _cookie.Read(Request);
        if (token != null)
            await _authService.LogoutAsync(token);

        _cookie.Delete(Response);
        return Ok(new { message = "Logged out." });
    }

    // Ends every session of the user, on every device: for a lost or shared device. Needs a valid access token,
    // so it can only be asked for by the signed-in user; other devices are signed out at their next refresh.
    [HttpPost("logout-everywhere")]
    [Authorize]
    [EnableRateLimiting(RateLimits.Refresh)]
    public async Task<IActionResult> LogoutEverywhere()
    {
        if (!_cookie.IsAllowedOrigin(Request))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "This origin may not use the session." });

        await _authService.LogoutEverywhereAsync(UserId);

        _cookie.Delete(Response);
        return Ok(new { message = "Signed out on every device." });
    }

    private IActionResult LockedOut(LoginResult result) =>
        StatusCode(StatusCodes.Status429TooManyRequests,
            ProblemResponses.TooManyRequests(HttpContext, result.RetryAfter, "Too many wrong passwords, so this account is locked for now."));

    private IActionResult SessionResult(AuthSession session)
    {
        _cookie.Write(Response, session.RefreshToken, session.RefreshTokenExpiresAt);
        // Tokens must not end up in a shared cache.
        Response.Headers.CacheControl = "no-store";
        return Ok(session.Response);
    }
}
