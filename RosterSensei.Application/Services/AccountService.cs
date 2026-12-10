using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;

namespace RosterSensei.Application.Services;

public class AccountService : IAccountService
{
    private readonly IUserRepository _userRepository;

    public AccountService(IUserRepository userRepository)
    {
        _userRepository = userRepository;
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

    private static AccountDto ToDto(AccountDetails account) => new()
    {
        DisplayName = account.DisplayName,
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
