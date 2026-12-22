using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;

namespace RosterSensei.Api.Controllers;

[Authorize]
[Route("api/[controller]")]
public class OpponentsController : ApiControllerBase
{
    private readonly IOpponentService _opponents;

    public OpponentsController(IOpponentService opponents)
    {
        _opponents = opponents;
    }

    // GET: /api/Opponents/{teamId}
    [HttpGet("{teamId}")]
    public async Task<IActionResult> Get(int teamId, CancellationToken cancellationToken)
        => ToActionResult(await _opponents.GetAsync(UserId, teamId, cancellationToken));

    // PUT: /api/Opponents/{teamId}/{opponentId}  (name and notes, with the version the edit started from)
    [HttpPut("{teamId}/{opponentId}")]
    public async Task<IActionResult> Update(int teamId, int opponentId, [FromBody] UpdateOpponentDto dto)
        => ToMessageResult(await _opponents.UpdateAsync(UserId, teamId, opponentId, dto));

    // POST: /api/Opponents/{teamId}/{opponentId}/merge  (into another one, which stays)
    [HttpPost("{teamId}/{opponentId}/merge")]
    public async Task<IActionResult> Merge(int teamId, int opponentId, [FromBody] MergeOpponentDto dto)
        => ToMessageResult(await _opponents.MergeAsync(UserId, teamId, opponentId, dto));

    // DELETE: /api/Opponents/{teamId}/{opponentId}/names/{nameId}
    [HttpDelete("{teamId}/{opponentId}/names/{nameId}")]
    public async Task<IActionResult> RemoveName(int teamId, int opponentId, int nameId)
        => ToMessageResult(await _opponents.RemoveNameAsync(UserId, teamId, opponentId, nameId));
}
