using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Api.Auth;
using RosterSensei.Api.Middleware;
using RosterSensei.Api.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace RosterSensei.Api.Controllers;

// Sign-up, login and the session. Login and refresh return a short-lived access token in the body and set
// the refresh token as an HttpOnly cookie (see RefreshTokenCookie).
[Route("api/[controller]")]
public class AuthController : ApiControllerBase
{
    private readonly IAuthService _authService;
    private readonly RefreshTokenCookie _cookie;

    public AuthController(IAuthService authService, RefreshTokenCookie cookie)
    {
        _authService = authService;
        _cookie = cookie;
    }

    [HttpPost("register")]
    [EnableRateLimiting(RateLimits.Register)]
    public async Task<IActionResult> Register([FromBody] RegisterDto dto)
    {
        var errors = await _authService.RegisterAsync(dto);

        if (errors.Count > 0)
            return BadRequest(errors);

        return Ok(new { message = "User registered successfully" });
    }

    [HttpPost("login")]
    [EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> Login([FromBody] LoginDto dto)
    {
        var result = await _authService.LoginAsync(dto);

        switch (result.Status)
        {
            case LoginStatus.LockedOut:
                return StatusCode(StatusCodes.Status429TooManyRequests,
                    ProblemResponses.TooManyRequests(HttpContext, result.RetryAfter, "Too many wrong passwords, so this account is locked for now."));
            case LoginStatus.Success:
                return SessionResult(result.Session!);
            default:
                return Unauthorized(new { message = "Invalid email or password" });
        }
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

    private IActionResult SessionResult(AuthSession session)
    {
        _cookie.Write(Response, session.RefreshToken, session.RefreshTokenExpiresAt);
        // Tokens must not end up in a shared cache.
        Response.Headers.CacheControl = "no-store";
        return Ok(session.Response);
    }
}
