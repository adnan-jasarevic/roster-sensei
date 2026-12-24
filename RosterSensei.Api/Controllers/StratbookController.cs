using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;

namespace RosterSensei.Api.Controllers;

// Every member reads the stratbook and adds notes. Strats, position names and round types are changed by
// the Owner, Captain, Officers and Coaches.
[Authorize]
[Route("api/teams/{teamId}/stratbook")]
public class StratbookController : ApiControllerBase
{
    private readonly IStratbookService _stratbook;

    public StratbookController(IStratbookService stratbook)
    {
        _stratbook = stratbook;
    }

    // GET: /api/teams/{teamId}/stratbook
    [HttpGet]
    public async Task<IActionResult> Get(int teamId, CancellationToken cancellationToken)
        => ToActionResult(await _stratbook.GetAsync(UserId, teamId, cancellationToken));

    // POST: /api/teams/{teamId}/stratbook/strats
    [HttpPost("strats")]
    public async Task<IActionResult> AddStrat(int teamId, [FromBody] SaveStratDto dto)
    {
        var result = await _stratbook.AddStratAsync(UserId, teamId, dto);
        return result.Success ? Ok(new { id = result.Data, message = "Strat added." }) : ToActionResult(result);
    }

    // PUT: /api/teams/{teamId}/stratbook/strats/{stratId}  (with the version the edit started from)
    [HttpPut("strats/{stratId}")]
    public async Task<IActionResult> UpdateStrat(int teamId, int stratId, [FromBody] SaveStratDto dto)
        => ToMessageResult(await _stratbook.UpdateStratAsync(UserId, teamId, stratId, dto));

    // DELETE: /api/teams/{teamId}/stratbook/strats/{stratId}
    [HttpDelete("strats/{stratId}")]
    public async Task<IActionResult> DeleteStrat(int teamId, int stratId)
        => ToMessageResult(await _stratbook.DeleteStratAsync(UserId, teamId, stratId));

    // GET: /api/teams/{teamId}/stratbook/strats/{stratId}/notes
    [HttpGet("strats/{stratId}/notes")]
    public async Task<IActionResult> GetNotes(int teamId, int stratId, CancellationToken cancellationToken)
        => ToActionResult(await _stratbook.GetNotesAsync(UserId, teamId, stratId, cancellationToken));

    // POST: /api/teams/{teamId}/stratbook/strats/{stratId}/notes
    [HttpPost("strats/{stratId}/notes")]
    public async Task<IActionResult> AddNote(int teamId, int stratId, [FromBody] AddStratNoteDto dto)
        => ToActionResult(await _stratbook.AddNoteAsync(UserId, teamId, stratId, dto));

    // DELETE: /api/teams/{teamId}/stratbook/strats/{stratId}/notes/{noteId}
    [HttpDelete("strats/{stratId}/notes/{noteId}")]
    public async Task<IActionResult> DeleteNote(int teamId, int stratId, int noteId)
        => ToMessageResult(await _stratbook.DeleteNoteAsync(UserId, teamId, stratId, noteId));

    // PUT: /api/teams/{teamId}/stratbook/positions  { "sides": { "T": { "names": ["Entry", ...] } } }
    [HttpPut("positions")]
    public async Task<IActionResult> SavePositions(int teamId, [FromBody] SaveStratPositionsDto dto)
        => ToMessageResult(await _stratbook.SavePositionsAsync(UserId, teamId, dto));

    // POST: /api/teams/{teamId}/stratbook/round-types  { "name": "Eco" }
    [HttpPost("round-types")]
    public async Task<IActionResult> AddRoundType(int teamId, [FromBody] AddStratRoundTypeDto dto)
        => ToMessageResult(await _stratbook.AddRoundTypeAsync(UserId, teamId, dto));

    // DELETE: /api/teams/{teamId}/stratbook/round-types/{roundTypeId}
    [HttpDelete("round-types/{roundTypeId}")]
    public async Task<IActionResult> DeleteRoundType(int teamId, int roundTypeId)
        => ToMessageResult(await _stratbook.DeleteRoundTypeAsync(UserId, teamId, roundTypeId));
}
