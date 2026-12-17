using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RosterSensei.Api.RateLimiting;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;

namespace RosterSensei.Api.Controllers;

// Calendars a team keeps in sync with its own through their links.
[Authorize]
[Route("api/teams/{teamId}/calendar-feeds")]
public class CalendarFeedsController : ApiControllerBase
{
    private readonly ICalendarFeedService _feedService;

    public CalendarFeedsController(ICalendarFeedService feedService)
    {
        _feedService = feedService;
    }

    // GET: /api/teams/{teamId}/calendar-feeds
    [HttpGet]
    public async Task<IActionResult> GetFeeds(int teamId, CancellationToken cancellationToken)
        => ToActionResult(await _feedService.GetAsync(UserId, teamId, cancellationToken));

    // POST: /api/teams/{teamId}/calendar-feeds
    [HttpPost]
    [EnableRateLimiting(RateLimits.CalendarImport)]
    public async Task<IActionResult> CreateFeed(int teamId, [FromBody] SaveCalendarFeedDto dto)
        => ToActionResult(await _feedService.CreateAsync(UserId, teamId, dto));

    // PUT: /api/teams/{teamId}/calendar-feeds/{feedId}
    [HttpPut("{feedId}")]
    [EnableRateLimiting(RateLimits.CalendarImport)]
    public async Task<IActionResult> UpdateFeed(int teamId, int feedId, [FromBody] SaveCalendarFeedDto dto)
        => ToActionResult(await _feedService.UpdateAsync(UserId, teamId, feedId, dto));

    // DELETE: /api/teams/{teamId}/calendar-feeds/{feedId}?keepEvents=true
    [HttpDelete("{feedId}")]
    public async Task<IActionResult> DeleteFeed(int teamId, int feedId, [FromQuery] bool keepEvents)
        => ToMessageResult(await _feedService.DeleteAsync(UserId, teamId, feedId, keepEvents));

    // POST: /api/teams/{teamId}/calendar-feeds/sync
    // Sent when the calendar opens; syncs the links that are due.
    [HttpPost("sync")]
    [EnableRateLimiting(RateLimits.CalendarSync)]
    public async Task<IActionResult> SyncDue(int teamId)
        => ToActionResult(await _feedService.SyncDueAsync(UserId, teamId));

    // POST: /api/teams/{teamId}/calendar-feeds/{feedId}/sync
    [HttpPost("{feedId}/sync")]
    [EnableRateLimiting(RateLimits.CalendarSync)]
    public async Task<IActionResult> SyncNow(int teamId, int feedId)
        => ToActionResult(await _feedService.SyncNowAsync(UserId, teamId, feedId));
}
