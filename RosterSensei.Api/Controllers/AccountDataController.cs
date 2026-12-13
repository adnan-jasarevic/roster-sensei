using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RosterSensei.Api.Auth;
using RosterSensei.Api.RateLimiting;
using RosterSensei.Application.Interfaces;

namespace RosterSensei.Api.Controllers;

// Download my data and Delete my account.
[Authorize]
[Route("api/account")]
public class AccountDataController : ApiControllerBase
{
    private readonly IAccountDataService _accountData;
    private readonly RefreshTokenCookie _cookie;

    public AccountDataController(IAccountDataService accountData, RefreshTokenCookie cookie)
    {
        _accountData = accountData;
        _cookie = cookie;
    }

    [HttpGet("data")]
    [EnableRateLimiting(RateLimits.AccountData)]
    public async Task<IActionResult> Download(CancellationToken cancellationToken)
    {
        var result = await _accountData.ExportAsync(UserId, cancellationToken);
        if (result.Success)
            Response.Headers.CacheControl = "no-store";
        return ToActionResult(result);
    }

    [HttpDelete]
    [EnableRateLimiting(RateLimits.AccountData)]
    public async Task<IActionResult> Delete()
    {
        var result = await _accountData.DeleteAccountAsync(UserId);
        // The session is gone with the account; the browser drops its cookie too.
        if (result.Success)
            _cookie.Delete(Response);
        return ToMessageResult(result);
    }
}
