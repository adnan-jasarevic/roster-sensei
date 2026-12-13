using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace RosterSensei.Api.Controllers;

// The signed-in user's own account settings.
[Authorize]
[Route("api/[controller]")]
public class AccountController : ApiControllerBase
{
    private readonly IAccountService _accountService;

    public AccountController(IAccountService accountService)
    {
        _accountService = accountService;
    }

    [HttpGet]
    public async Task<IActionResult> GetAccount(CancellationToken cancellationToken)
        => ToActionResult(await _accountService.GetAccountAsync(UserId, cancellationToken));

    [HttpPut("display-name")]
    public async Task<IActionResult> ChangeDisplayName([FromBody] ChangeDisplayNameDto dto)
        => ToActionResult(await _accountService.ChangeDisplayNameAsync(UserId, dto));
}
