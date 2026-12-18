using RosterSensei.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace RosterSensei.Api.Controllers;

// Usage numbers for the admin, the same account that reads the feedback inbox (Feedback:AdminSteamId).
// Everyone else gets 404, as if the endpoint didn't exist.
[Authorize]
[Route("api/admin/stats")]
public class AdminStatsController : ApiControllerBase
{
    private readonly IAdminStatsService _stats;
    private readonly IFeedbackService _feedback;

    public AdminStatsController(IAdminStatsService stats, IFeedbackService feedback)
    {
        _stats = stats;
        _feedback = feedback;
    }

    // GET: /api/admin/stats
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        if (!await _feedback.IsAdminAsync(UserId, cancellationToken))
            return NotFound();
        return Ok(await _stats.GetAsync(cancellationToken));
    }
}
