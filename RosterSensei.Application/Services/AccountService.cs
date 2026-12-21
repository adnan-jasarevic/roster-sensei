using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;

namespace RosterSensei.Application.Services;

public class AccountService : IAccountService
{
    private const string SteamTaken = "This Steam account already has its own Roster Sensei account. Sign in with Steam to use that one, or delete it first to link Steam here.";
    private const string OtherSteamLinked = "Your account already has a different Steam account.";

    private readonly IUserRepository _userRepository;
    private readonly ISteamProfileProvider _profiles;
    private readonly TimeProvider _time;

    public AccountService(IUserRepository userRepository, ISteamProfileProvider profiles, TimeProvider time)
    {
        _userRepository = userRepository;
        _profiles = profiles;
        _time = time;
    }

    public async Task<Result<AccountDto>> GetAccountAsync(string userId, CancellationToken cancellationToken = default)
    {
        var account = await _userRepository.GetAccountAsync(userId, cancellationToken);
        if (account == null)
            return Result<AccountDto>.NotFound("User not found.");

        // The stored name and avatar: this page never waits on Steam.
        return Result<AccountDto>.SuccessResult(ToDto(account));
    }

    public async Task<Result<AccountDto>> ChangeDisplayNameAsync(string userId, ChangeDisplayNameDto dto)
    {
        // The validator already refused names that aren't clean, so this only trims what it allowed.
        var name = DisplayName.Clean(dto.DisplayName);

        var outcome = await _userRepository.SetDisplayNameAsync(userId, name);
        if (outcome == WriteOutcome.Conflict)
            return Result<AccountDto>.Conflict("Someone else already uses this name. Try another one.");
        if (outcome != WriteOutcome.Done)
            return Result<AccountDto>.NotFound("User not found.");

        return await GetAccountAsync(userId, CancellationToken.None);
    }

    public async Task<Result<AccountDto>> LinkSteamAsync(string userId, string steamId)
    {
        var account = await _userRepository.GetAccountAsync(userId);
        if (account == null)
            return Result<AccountDto>.NotFound("User not found.");
        // Swapping one proven Steam account for another isn't offered: the account may sign in only through it.
        if (account.Steam.Verified && account.Steam.SteamId != null && account.Steam.SteamId != steamId)
            return Result<AccountDto>.Conflict(OtherSteamLinked);

        var outcome = await _userRepository.LinkVerifiedSteamIdAsync(userId, steamId);
        if (outcome == WriteOutcome.Conflict)
            return Result<AccountDto>.Conflict(SteamTaken);
        if (outcome != WriteOutcome.Done)
            return Result<AccountDto>.NotFound("User not found.");

        // A fresh link: the name and avatar are worth one lookup now, so the user sees them straight away.
        // The link itself is already saved; if Steam doesn't answer, the background refresh fills them in soon.
        var profiles = await _profiles.GetProfilesAsync([steamId], CancellationToken.None);
        if (profiles.TryGetValue(steamId, out var profile))
            await _userRepository.SaveSteamProfileAsync(userId, steamId, profile, _time.GetUtcNow().UtcDateTime + SteamProfileRefresh.Interval);

        return await GetAccountAsync(userId, CancellationToken.None);
    }

    private static AccountDto ToDto(AccountDetails account) => new()
    {
        DisplayName = account.DisplayName,
        Email = account.Email,
        HasPassword = account.HasPassword,
        Steam = new SteamAccountDto
        {
            SteamId = account.Steam.SteamId,
            ProfileUrl = account.Steam.SteamId == null ? null : SteamId.ProfileUrl(account.Steam.SteamId),
            Verified = account.Steam.SteamId != null && account.Steam.Verified,
            PersonaName = account.Steam.SteamId == null ? null : account.Steam.PersonaName,
            AvatarUrl = account.Steam.SteamId == null ? null : account.Steam.AvatarUrl
        }
    };
}
