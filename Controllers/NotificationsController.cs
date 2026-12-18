using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ISKOTrack.Controllers;

[Authorize(Roles = "Student")]
public class NotificationsController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly NotificationService _notifications;

    public NotificationsController(
        UserManager<ApplicationUser> userManager,
        NotificationService notifications)
    {
        _userManager = userManager;
        _notifications = notifications;
    }

    public async Task<IActionResult> Index()
    {
        var userId = CurrentUserId();

        await _notifications.SyncDeadlineRemindersAsync(userId);

        return View(await _notifications.GetInboxAsync(userId));
    }

    // Marks one notification as read, then goes to the page it is about.
    public async Task<IActionResult> Open(int id)
    {
        var item = await _notifications.OpenAsync(CurrentUserId(), id);

        if (item == null)
        {
            return NotFound();
        }

        if (!string.IsNullOrEmpty(item.Url) && Url.IsLocalUrl(item.Url))
        {
            return LocalRedirect(item.Url);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead()
    {
        await _notifications.MarkAllReadAsync(CurrentUserId());

        return RedirectToAction(nameof(Index));
    }

    private string CurrentUserId()
    {
        return _userManager.GetUserId(User)
            ?? throw new InvalidOperationException(
                "Current user was not found.");
    }
}
