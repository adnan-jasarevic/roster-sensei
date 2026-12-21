using RosterSensei.Application.Common;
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
    private const string NameTaken = "Someone else already uses this name. Try another one.";
    private const string EmailTaken = "There's already an account with this email. Sign in instead.";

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

    public async Task<AuthSession?> StartSessionAsync(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
            return null;

        var refreshToken = await _refreshTokens.IssueAsync(user.Id);
        return Session(user, refreshToken);
    }

    public async Task<Result<AuthSession>> RegisterAsync(RegisterDto dto)
    {
        // The validator already refused names that aren't clean, so this only trims what it allowed.
        var email = string.IsNullOrWhiteSpace(dto.Email) ? null : dto.Email.Trim();
        var user = new AppUser { UserName = DisplayName.Clean(dto.Username), Email = email };

        // Emails are optional, so Identity's own check (which would require one) is off; the unique index
        // still stops two sign-ups with the same email at the same moment.
        if (email != null && await _userManager.FindByEmailAsync(email) != null)
            return Result<AuthSession>.Conflict(EmailTaken);

        var result = await _userManager.CreateUserAsync(_db, user, dto.Password);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.DuplicateUserName)))
                return Result<AuthSession>.Conflict(NameTaken);
            if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.DuplicateEmail)))
                return Result<AuthSession>.Conflict(EmailTaken);
            return Result<AuthSession>.Failure(string.Join(" ", result.Errors.Select(e => e.Description)));
        }

        var refreshToken = await _refreshTokens.IssueAsync(user.Id);
        return Result<AuthSession>.SuccessResult(Session(user, refreshToken));
    }

    public async Task<LoginResult> LoginAsync(LoginDto dto)
    {
        var user = await FindForLoginAsync(dto.Login);
        // Accounts made through Steam have no password, and deleted ones have none left.
        if (user == null || user.PasswordHash == null || user.DeletedAt != null)
            return new LoginResult(LoginStatus.WrongCredentials);

        var check = await CheckPasswordAsync(user, dto.Password);
        if (check != null)
            return check;

        var refreshToken = await _refreshTokens.IssueAsync(user.Id);
        return new LoginResult(LoginStatus.Success, Session(user, refreshToken));
    }

    public async Task<LoginResult> ChangePasswordAsync(string userId, ChangePasswordDto dto)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null || user.PasswordHash == null || user.DeletedAt != null)
            return new LoginResult(LoginStatus.WrongCredentials);

        var check = await CheckPasswordAsync(user, dto.CurrentPassword);
        if (check != null)
            return check;

        // A single UPDATE that only goes through while the old password is still in place, so two changes at
        // the same moment can't both win, and nothing else on the account is overwritten. The new security
        // stamp marks the old password as gone.
        var hash = _userManager.PasswordHasher.HashPassword(user, dto.NewPassword);
        var updated = await _db.Users
            .Where(u => u.Id == userId && u.PasswordHash == user.PasswordHash)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.PasswordHash, hash)
                .SetProperty(u => u.SecurityStamp, Guid.NewGuid().ToString())
                .SetProperty(u => u.ConcurrencyStamp, Guid.NewGuid().ToString())
                .SetProperty(u => u.AccessFailedCount, 0));
        if (updated != 1)
            return new LoginResult(LoginStatus.WrongCredentials);

        // Whoever knew the old password is signed out everywhere; this device gets a fresh session.
        await _refreshTokens.RevokeAllAsync(userId);
        var refreshToken = await _refreshTokens.IssueAsync(userId);
        return new LoginResult(LoginStatus.Success, Session(user, refreshToken));
    }

    // An email when it looks like one and an account has it, otherwise a display name.
    private async Task<AppUser?> FindForLoginAsync(string login)
    {
        var value = login.Trim();
        if (value.Contains('@') && await _userManager.FindByEmailAsync(value) is { } byEmail)
            return byEmail;
        var name = DisplayName.Clean(value);
        return name.Length == 0 ? null : await _userManager.FindByNameAsync(name);
    }

    // Null when the password is right (and clears the count of wrong ones); otherwise why it isn't accepted.
    private async Task<LoginResult?> CheckPasswordAsync(AppUser user, string password)
    {
        // A locked account isn't checked at all, so guesses during the lockout learn nothing.
        // Even the right password waits it out.
        if (user.LockoutEnd > _time.GetUtcNow())
            return LockedOut(user.LockoutEnd.Value);

        if (!await _userManager.CheckPasswordAsync(user, password))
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
        return null;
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

    private LoginResult LockedOut(DateTimeOffset lockoutEnd)
    {
        var retryAfter = lockoutEnd - _time.GetUtcNow();
        return new LoginResult(LoginStatus.LockedOut, RetryAfter: retryAfter > TimeSpan.Zero ? retryAfter : TimeSpan.FromSeconds(1));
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

    public Task LogoutEverywhereAsync(string userId) => _refreshTokens.RevokeAllAsync(userId);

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
            new Claim(JwtRegisteredClaimNames.Sub, user.Id)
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
