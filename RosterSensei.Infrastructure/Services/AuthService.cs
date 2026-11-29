using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Infrastructure.Identity;
using RosterSensei.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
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

    public AuthService(UserManager<AppUser> userManager, AppDbContext db, IConfiguration configuration)
    {
        _userManager = userManager;
        _db = db;
        _configuration = configuration;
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

    // After this many wrong passwords in a row the account is locked for LockoutDuration.
    public const int MaxFailedLogins = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public async Task<LoginResult> LoginAsync(LoginDto dto)
    {
        var user = await _userManager.FindByEmailAsync(dto.Email);
        if (user == null)
            return new LoginResult(LoginStatus.WrongCredentials);

        // A locked account isn't checked at all, so guesses during the lockout learn nothing.
        if (user.LockoutEnd > DateTimeOffset.UtcNow)
            return new LoginResult(LoginStatus.LockedOut);

        if (!await _userManager.CheckPasswordAsync(user, dto.Password))
        {
            var locked = await RecordFailedLoginAsync(user.Id);
            return new LoginResult(locked ? LoginStatus.LockedOut : LoginStatus.WrongCredentials);
        }

        if (user.AccessFailedCount > 0)
        {
            await _db.Users
                .Where(u => u.Id == user.Id && u.AccessFailedCount > 0)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.AccessFailedCount, 0));
        }

        return new LoginResult(LoginStatus.Success, new AuthResponseDto
        {
            Token = GenerateJwtToken(user),
            Username = user.UserName!
        });
    }

    // Counts a wrong password and locks the account once the count reaches MaxFailedLogins. Both steps
    // are single UPDATE statements, so parallel guesses can't lose a count the way a read-then-save would.
    // Returns true when this attempt started the lockout.
    private async Task<bool> RecordFailedLoginAsync(string userId)
    {
        await _db.Users
            .Where(u => u.Id == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.AccessFailedCount, u => u.AccessFailedCount + 1));

        var lockoutEnd = DateTimeOffset.UtcNow.Add(LockoutDuration);
        var locked = await _db.Users
            .Where(u => u.Id == userId && u.AccessFailedCount >= MaxFailedLogins)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.AccessFailedCount, 0)
                .SetProperty(u => u.LockoutEnd, lockoutEnd));

        return locked > 0;
    }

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

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = DateTime.UtcNow.AddHours(2),
            Issuer = jwtSettings["Issuer"],
            Audience = jwtSettings["Audience"],
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256Signature)
        };

        var tokenHandler = new JwtSecurityTokenHandler();
        var token = tokenHandler.CreateToken(tokenDescriptor);

        return tokenHandler.WriteToken(token);
    }
}
