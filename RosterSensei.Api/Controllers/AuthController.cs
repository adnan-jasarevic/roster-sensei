using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RosterSensei.Api.RateLimiting;

namespace RosterSensei.Api.Controllers;

[Route("api/[controller]")]
public class AuthController : ApiControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService)
    {
        _authService = authService;
    }

    [HttpPost("register")]
    [EnableRateLimiting(AuthRateLimits.Register)]
    public async Task<IActionResult> Register([FromBody] RegisterDto dto)
    {
        var errors = await _authService.RegisterAsync(dto);

        if (errors.Count > 0)
            return BadRequest(errors);

        return Ok(new { message = "User registered successfully" });
    }

    [HttpPost("login")]
    [EnableRateLimiting(AuthRateLimits.Login)]
    public async Task<IActionResult> Login([FromBody] LoginDto dto)
    {
        var result = await _authService.LoginAsync(dto);

        return result.Status switch
        {
            LoginStatus.Success => Ok(result.Response),
            LoginStatus.LockedOut => Unauthorized(new { message = "Too many wrong passwords. This account is locked for 15 minutes." }),
            _ => Unauthorized(new { message = "Invalid email or password" })
        };
    }
}
