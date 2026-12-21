using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RosterSensei.Api.RateLimiting;
using RosterSensei.Application.Interfaces;

namespace RosterSensei.Api.Controllers;

// The signed-in user's private calendar link, shown on the Account page.
[Authorize]
[Route("api/account/calendar-link")]
public class CalendarSubscriptionController : ApiControllerBase
{
    private readonly ICalendarSubscriptionService _service;

    public CalendarSubscriptionController(ICalendarSubscriptionService service)
    {
        _service = service;
    }

    // GET: /api/account/calendar-link
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
        => ToActionResult(await _service.GetAsync(UserId, cancellationToken));

    // POST: /api/account/calendar-link
    // Makes the link, or a new one in place of the old.
    [HttpPost]
    public async Task<IActionResult> Reset()
        => ToActionResult(await _service.ResetAsync(UserId));

    // DELETE: /api/account/calendar-link
    [HttpDelete]
    public async Task<IActionResult> TurnOff()
        => ToMessageResult(await _service.TurnOffAsync(UserId));
}

// The calendar itself, fetched by calendar apps, which can't sign in: the token in the address is the key.
[AllowAnonymous]
[Route("api/calendar")]
public class CalendarSubscriptionFeedController : ControllerBase
{
    private readonly ICalendarSubscriptionService _service;

    public CalendarSubscriptionFeedController(ICalendarSubscriptionService service)
    {
        _service = service;
    }

    // GET: /api/calendar/{token}.ics
    [HttpGet("{token}.ics")]
    [EnableRateLimiting(RateLimits.CalendarSubscription)]
    public async Task<IActionResult> Get(string token, CancellationToken cancellationToken)
    {
        var ics = await _service.GetCalendarAsync(token, cancellationToken);
        if (ics == null)
            return NotFound();

        // Always the latest: calendar apps already decide for themselves how often to ask.
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Robots-Tag"] = "noindex";
        return Content(ics, "text/calendar; charset=utf-8", Encoding.UTF8);
    }
}
