using RosterSensei.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace RosterSensei.Api.Controllers;

// The signed-in user's notifications, shown in the bell next to their pending invites.
[Authorize]
[Route("api/notifications")]
public class NotificationsController : ApiControllerBase
{
    private readonly INotificationService _notificationService;

    public NotificationsController(INotificationService notificationService)
    {
        _notificationService = notificationService;
    }

    // GET: /api/notifications
    [HttpGet]
    public async Task<IActionResult> GetMine(CancellationToken cancellationToken)
        => Ok(await _notificationService.GetMineAsync(UserId, cancellationToken));

    // GET: /api/notifications/unread-count
    [HttpGet("unread-count")]
    public async Task<IActionResult> GetUnreadCount(CancellationToken cancellationToken)
        => Ok(await _notificationService.GetUnreadCountAsync(UserId, cancellationToken));

    // POST: /api/notifications/5/read
    [HttpPost("{notificationId}/read")]
    public async Task<IActionResult> MarkRead(int notificationId)
        => ToMessageResult(await _notificationService.MarkReadAsync(UserId, notificationId));

    // POST: /api/notifications/read-all
    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead()
        => ToMessageResult(await _notificationService.MarkAllReadAsync(UserId));

    // DELETE: /api/notifications/5
    [HttpDelete("{notificationId}")]
    public async Task<IActionResult> Dismiss(int notificationId)
        => ToMessageResult(await _notificationService.DismissAsync(UserId, notificationId));
}
