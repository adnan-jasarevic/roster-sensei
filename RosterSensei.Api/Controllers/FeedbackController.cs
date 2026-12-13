using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Api.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace RosterSensei.Api.Controllers;

// The feedback form. Anyone signed in can send; reading and deleting is for the admin only and answers 404
// to everyone else, as if those endpoints didn't exist.
[Authorize]
[Route("api/feedback")]
public class FeedbackController : ApiControllerBase
{
    private readonly IFeedbackService _feedbackService;

    public FeedbackController(IFeedbackService feedbackService)
    {
        _feedbackService = feedbackService;
    }

    // POST: /api/feedback  { "message": "...", "page": "/calendar" }
    [HttpPost]
    [EnableRateLimiting(RateLimits.Feedback)]
    public async Task<IActionResult> Send([FromBody] SendFeedbackDto dto)
        => ToMessageResult(await _feedbackService.SendAsync(UserId, dto));

    // GET: /api/feedback/admin  (200 means this user is the admin)
    [HttpGet("admin")]
    public async Task<IActionResult> GetAdminStatus(CancellationToken cancellationToken)
        => await _feedbackService.IsAdminAsync(UserId, cancellationToken) ? NoContent() : NotFound();

    // GET: /api/feedback/inbox
    [HttpGet("inbox")]
    public async Task<IActionResult> GetInbox(CancellationToken cancellationToken)
    {
        if (!await _feedbackService.IsAdminAsync(UserId, cancellationToken))
            return NotFound();
        return Ok(await _feedbackService.GetLatestAsync(cancellationToken));
    }

    // DELETE: /api/feedback/5
    [HttpDelete("{feedbackId}")]
    public async Task<IActionResult> Delete(int feedbackId)
    {
        if (!await _feedbackService.IsAdminAsync(UserId))
            return NotFound();
        return ToMessageResult(await _feedbackService.DeleteAsync(feedbackId));
    }
}
