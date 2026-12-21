using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

public interface IAccountService
{
    Task<Result<AccountDto>> GetAccountAsync(string userId, CancellationToken cancellationToken = default);

    Task<Result<AccountDto>> ChangeDisplayNameAsync(string userId, ChangeDisplayNameDto dto);

    // Links the Steam account the user just proved they own (see ISteamSignInService.CompleteLinkAsync), so
    // they can also sign in with it and their team sees its name and avatar. Conflict when that Steam account
    // has its own Roster Sensei account, or this account already has a different one.
    Task<Result<AccountDto>> LinkSteamAsync(string userId, string steamId);
}
