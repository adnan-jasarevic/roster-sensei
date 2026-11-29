using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Infrastructure.Identity;
using RosterSensei.Infrastructure.Persistence;
using RosterSensei.Infrastructure.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace RosterSensei.Infrastructure.Services;

public class AuthService : IAuthService
{
    private readonly UserManager<AppUser> _userManager;
    private readonly AppDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly RefreshTokenStore _refreshTokens;
    private readonly AuthTokenSettings _settings;
    private readonly TimeProvider _time;
    private readonly ILogger<AuthService> _logger;

    public AuthService(UserManager<AppUser> userManager, AppDbContext db, IConfiguration configuration,
        RefreshTokenStore refreshTokens, AuthTokenSettings settings, TimeProvider time, ILogger<AuthService> logger)
    {
        _userManager = userManager;
        _db = db;
        _configuration = configuration;
        _refreshTokens = refreshTokens;
        _settings = settings;
        _time = time;
        _logger = logger;
    }

    public async Task<IReadOnlyList<AuthError>> RegisterAsync(RegisterDto dto)
    {
        var user = new AppUser
        {
            UserName = dto.Username,
            Email = dto.Email
        };

        var result = await _userManager.CreateUserAsync(_db, user, dto.Password);

        return result.Errors.Select(e => new AuthError(e.Code, e.Description)).ToList();
    }

    public async Task<LoginResult> LoginAsync(LoginDto dto)
    {
        var user = await _userManager.FindByEmailAsync(dto.Email);
        if (user == null)
            return new LoginResult(LoginStatus.WrongCredentials);

        // A locked account isn't checked at all, so guesses during the lockout learn nothing.
        // Even the right password waits it out.
        if (user.LockoutEnd > _time.GetUtcNow())
            return LockedOut(user.LockoutEnd.Value);

        if (!await _userManager.CheckPasswordAsync(user, dto.Password))
        {
            var lockoutEnd = await RecordFailedLoginAsync(user.Id);
            return lockoutEnd.HasValue ? LockedOut(lockoutEnd.Value) : new LoginResult(LoginStatus.WrongCredentials);
        }

        if (user.AccessFailedCount > 0)
        {
            await _db.Users
                .Where(u => u.Id == user.Id && u.AccessFailedCount > 0)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.AccessFailedCount, 0));
        }

        var refreshToken = await _refreshTokens.IssueAsync(user.Id);
        return new LoginResult(LoginStatus.Success, Session(user, refreshToken));
    }

    // Counts a wrong password and locks the account once the count reaches Lockout:MaxFailedAttempts, for
    // Lockout:Minutes. Both steps are single UPDATE statements, so parallel guesses can't lose a count the
    // way a read-then-save would. Returns the lockout end when this attempt started the lockout.
    private async Task<DateTimeOffset?> RecordFailedLoginAsync(string userId)
    {
        var lockout = _userManager.Options.Lockout;

        await _db.Users
            .Where(u => u.Id == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.AccessFailedCount, u => u.AccessFailedCount + 1));

        var lockoutEnd = _time.GetUtcNow().Add(lockout.DefaultLockoutTimeSpan);
        var locked = await _db.Users
            .Where(u => u.Id == userId && u.AccessFailedCount >= lockout.MaxFailedAccessAttempts)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.AccessFailedCount, 0)
                .SetProperty(u => u.LockoutEnd, lockoutEnd));

        return locked > 0 ? lockoutEnd : null;
    }

    public async Task<AuthSession?> RefreshAsync(string refreshToken)
    {
        var outcome = await _refreshTokens.RotateAsync(refreshToken);
        if (outcome.Status == RefreshStatus.Reused)
        {
            _logger.LogWarning("A replaced refresh token was used again for user {UserId}; all tokens of that login were revoked.", outcome.UserId);
            return null;
        }
        if (outcome.Status != RefreshStatus.Rotated)
            return null;

        var user = await _userManager.FindByIdAsync(outcome.UserId!);
        if (user == null)
            return null;

        return Session(user, outcome.Token!);
    }

    public Task LogoutAsync(string refreshToken) => _refreshTokens.RevokeAsync(refreshToken);

    private LoginResult LockedOut(DateTimeOffset lockoutEnd)
    {
        var retryAfter = lockoutEnd - _time.GetUtcNow();
        return new LoginResult(LoginStatus.LockedOut, RetryAfter: retryAfter > TimeSpan.Zero ? retryAfter : TimeSpan.FromSeconds(1));
    }

    private AuthSession Session(AppUser user, IssuedRefreshToken refreshToken) => new(
        new AuthResponseDto { Token = GenerateJwtToken(user), Username = user.UserName! },
        refreshToken.Token,
        refreshToken.ExpiresAt);

    private string GenerateJwtToken(AppUser user)
    {
        var jwtSettings = _configuration.GetSection("Jwt");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings["Key"]!));

        var claims = new List<Claim>
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id),
            new Claim(JwtRegisteredClaimNames.Email, user.Email!),
            new Claim(ClaimTypes.Name, user.UserName!)
        };

        var now = _time.GetUtcNow().UtcDateTime;
        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now,
            NotBefore = now,
            Expires = now + _settings.AccessTokenLifetime,
            Issuer = jwtSettings["Issuer"],
            Audience = jwtSettings["Audience"],
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256Signature)
        };

        var tokenHandler = new JwtSecurityTokenHandler();
        var token = tokenHandler.CreateToken(tokenDescriptor);

        return tokenHandler.WriteToken(token);
    }
}
