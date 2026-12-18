using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace RosterSensei.Api.Controllers;

// The browser reads demo files itself and only sends their scoreboard here.
[Authorize]
[Route("api/[controller]")]
public class DemoImportController : ApiControllerBase
{
    private readonly IDemoImportService _demoImportService;

    public DemoImportController(IDemoImportService demoImportService)
    {
        _demoImportService = demoImportService;
    }

    // GET: /api/DemoImport/status
    [HttpGet("status")]
    public IActionResult GetStatus()
        => ToActionResult(_demoImportService.GetStatus());

    // POST: /api/DemoImport/{teamId}/preview: a demo for a match that isn't saved yet
    [HttpPost("{teamId}/preview")]
    public async Task<IActionResult> PreviewNew(int teamId, [FromBody] PreviewDemoImportDto dto)
        => ToActionResult(await _demoImportService.PreviewNewAsync(UserId, teamId, dto));

    // POST: /api/DemoImport/{teamId}: adds a match with its demos, or fills one waiting for its result
    [HttpPost("{teamId}")]
    public async Task<IActionResult> AddFromDemos(int teamId, [FromBody] AddMatchFromDemosDto dto)
        => ToActionResult(await _demoImportService.AddFromDemosAsync(UserId, teamId, dto));

    // POST: /api/DemoImport/{teamId}/{matchId}/preview
    [HttpPost("{teamId}/{matchId}/preview")]
    public async Task<IActionResult> Preview(int teamId, int matchId, [FromBody] PreviewDemoImportDto dto)
        => ToActionResult(await _demoImportService.PreviewAsync(UserId, teamId, matchId, dto));

    // POST: /api/DemoImport/{teamId}/{matchId}
    [HttpPost("{teamId}/{matchId}")]
    public async Task<IActionResult> Apply(int teamId, int matchId, [FromBody] ApplyDemoImportDto dto)
        => ToActionResult(await _demoImportService.ApplyAsync(UserId, teamId, matchId, dto));
}
