using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RosterSensei.Api.RateLimiting;

namespace RosterSensei.Api.Controllers;

[Authorize]
[Route("api/teams/{teamId}/events")]
public class EventsController : ApiControllerBase
{
    private readonly ITeamEventService _eventService;
    private readonly ICalendarImportService _importService;
    private readonly ICalendarFeedService _feedService;

    public EventsController(ITeamEventService eventService, ICalendarImportService importService, ICalendarFeedService feedService)
    {
        _eventService = eventService;
        _importService = importService;
        _feedService = feedService;
    }

    // GET: /api/teams/{teamId}/events?from=...&to=...
    [HttpGet]
    public async Task<IActionResult> GetEvents(int teamId, [FromQuery] DateTime from, [FromQuery] DateTime to, CancellationToken cancellationToken)
        => ToActionResult(await _eventService.GetEventsAsync(UserId, teamId, from.ToUniversalTime(), to.ToUniversalTime(), cancellationToken));

    // POST: /api/teams/{teamId}/events
    [HttpPost]
    public async Task<IActionResult> CreateEvent(int teamId, [FromBody] SaveTeamEventDto dto)
        => ToActionResult(await _eventService.CreateEventAsync(UserId, teamId, dto));

    // PUT: /api/teams/{teamId}/events/{eventId}
    [HttpPut("{eventId}")]
    public async Task<IActionResult> UpdateEvent(int teamId, int eventId, [FromBody] SaveTeamEventDto dto)
        => ToActionResult(await _eventService.UpdateEventAsync(UserId, teamId, eventId, dto));

    // DELETE: /api/teams/{teamId}/events/{eventId}
    [HttpDelete("{eventId}")]
    public async Task<IActionResult> DeleteEvent(int teamId, int eventId)
        => ToMessageResult(await _eventService.DeleteEventAsync(UserId, teamId, eventId));

    // POST: /api/teams/{teamId}/events/import
    // One batch of events read from a calendar file in the browser. 500 events at their longest fit in 2 MB.
    [HttpPost("import")]
    [RequestSizeLimit(2_000_000)]
    [EnableRateLimiting(RateLimits.CalendarImport)]
    public async Task<IActionResult> ImportEvents(int teamId, [FromBody] ImportCalendarEventsDto dto)
        => ToActionResult(await _importService.ImportAsync(UserId, teamId, dto));

    // POST: /api/teams/{teamId}/events/import-link
    // A one-time import from a calendar link, read here instead of in the browser.
    [HttpPost("import-link")]
    [EnableRateLimiting(RateLimits.CalendarImport)]
    public async Task<IActionResult> ImportLink(int teamId, [FromBody] ImportCalendarLinkDto dto)
        => ToActionResult(await _feedService.ImportLinkAsync(UserId, teamId, dto));
}
