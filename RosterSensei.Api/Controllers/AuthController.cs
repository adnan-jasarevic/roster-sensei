using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Api.Auth;
using RosterSensei.Api.Middleware;
using RosterSensei.Api.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace RosterSensei.Api.Controllers;

// Signing in through Steam and the session. Signing in and refresh return a short-lived access token in the
// body and set the refresh token as an HttpOnly cookie (see RefreshTokenCookie).
[Route("api/[controller]")]
public class AuthController : ApiControllerBase
{
    private readonly IAuthService _authService;
    private readonly ISteamSignInService _steamSignIn;
    private readonly RefreshTokenCookie _cookie;
    private readonly SteamSignInCookie _steamCookie;

    public AuthController(IAuthService authService, ISteamSignInService steamSignIn, RefreshTokenCookie cookie, SteamSignInCookie steamCookie)
    {
        _authService = authService;
        _steamSignIn = steamSignIn;
        _cookie = cookie;
        _steamCookie = steamCookie;
    }

    // Step 1 of signing in: returns the Steam page to send the browser to. Steam sends the user back to
    // returnUrl, whose origin must be one of Cors:AllowedOrigins.
    [HttpPost("steam")]
    [EnableRateLimiting(RateLimits.SignIn)]
    public IActionResult StartSteamSignIn([FromBody] StartSteamSignInDto dto)
    {
        if (!_cookie.IsAllowedOrigin(Request))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "This origin may not sign in." });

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
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "This origin may not sign in." });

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

    private IActionResult SessionResult(AuthSession session)
    {
        _cookie.Write(Response, session.RefreshToken, session.RefreshTokenExpiresAt);
        // Tokens must not end up in a shared cache.
        Response.Headers.CacheControl = "no-store";
        return Ok(session.Response);
    }
}
