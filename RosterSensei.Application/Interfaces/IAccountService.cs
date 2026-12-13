using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

public interface IAccountService
{
    Task<Result<AccountDto>> GetAccountAsync(string userId, CancellationToken cancellationToken = default);

    Task<Result<AccountDto>> ChangeDisplayNameAsync(string userId, ChangeDisplayNameDto dto);
}
