using System.Security.Claims;
using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Controllers;

[Authorize(Roles = "Student")]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class NotificationsController(ApplicationDbContext db) : Controller
{
    private string StudentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("Missing student identity.");

    private IQueryable<Notification> Mine =>
        db.Notifications.Where(n => n.StudentProfile.UserId == StudentUserId);

    private Task<int?> ProfileId() => db.StudentProfiles
        .Where(p => p.UserId == StudentUserId).Select(p => (int?)p.StudentProfileId)
        .SingleOrDefaultAsync();

    [HttpGet]
    public async Task<IActionResult> Index(string filter = "all", int pageNumber = 1)
    {
        var id = await ProfileId();
        if (id == null)
            return View(new NotificationInbox([], new(), "all", 1, false, 0, false));

        const int pageSize = 20;
        var all = Mine.AsNoTracking();
        var unread = await all.CountAsync(n => n.ReadAtUtc == null);
        var query = filter switch
        {
            "all" => all,
            "unread" => all.Where(n => n.ReadAtUtc == null),
            "status" => all.Where(n => n.Kind == NoticeKind.Application || n.Kind == NoticeKind.Document),
            "availability" => all.Where(n => n.Kind == NoticeKind.Availability || n.Kind == NoticeKind.Match),
            "deadlines" => all.Where(n => n.Kind == NoticeKind.Deadline),
            "announcements" => all.Where(n => n.Kind == NoticeKind.Announcement),
            _ => null
        };
        if (query == null || pageNumber < 1 || pageNumber > int.MaxValue / pageSize) return BadRequest();

        var rows = await query.OrderByDescending(n => n.CreatedAtUtc)
            .ThenByDescending(n => n.NotificationId)
            .Skip((pageNumber - 1) * pageSize).Take(pageSize + 1).ToListAsync();
        var options = await db.NotificationPreferences.FindAsync(id.Value) ?? new NotificationPreferences();
        return View(new NotificationInbox(rows.Take(pageSize).ToList(), options, filter,
            pageNumber, rows.Count > pageSize, unread, true));
    }

    [HttpPost]
    public async Task<IActionResult> Read(int id, bool open = false, string filter = "all", int pageNumber = 1)
    {
        var notice = await Mine.SingleOrDefaultAsync(n => n.NotificationId == id);
        if (notice == null) return NotFound();
        if (notice.ReadAtUtc == null)
        {
            notice.ReadAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }
        if (!open) return RedirectToAction(nameof(Index), new { filter, pageNumber });
        return notice.Kind switch
        {
            NoticeKind.Application => RedirectToAction("Details", "Applications", new { id = notice.ApplicationId }),
            NoticeKind.Document => RedirectToAction("Index", "ApplicationDocuments", new { applicationId = notice.ApplicationId }),
            NoticeKind.Announcement => RedirectToAction("Details", "Announcements", new { id = notice.AnnouncementId }),
            _ => RedirectToAction("Details", "Scholarships", new { id = notice.ScholarshipId })
        };
    }

    [HttpPost]
    public async Task<IActionResult> ReadAll()
    {
        var now = DateTime.UtcNow;
        await Mine.Where(n => n.ReadAtUtc == null)
            .ExecuteUpdateAsync(fields => fields.SetProperty(n => n.ReadAtUtc, now));
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Preferences(
        [Bind(Prefix = "Preferences")] NotificationChoices choices)
    {
        var id = await ProfileId();
        if (id == null) return Forbid();
        if (!ModelState.IsValid) return BadRequest();
        var options = await db.NotificationPreferences.FindAsync(id.Value);
        if (options == null)
        {
            options = new NotificationPreferences { StudentProfileId = id.Value };
            db.NotificationPreferences.Add(options);
        }

        options.ApplicationUpdates = choices.ApplicationUpdates;
        options.DocumentReviews = choices.DocumentReviews;
        options.Availability = choices.Availability;
        options.Matches = choices.Matches;
        options.SevenDays = choices.SevenDays;
        options.ThreeDays = choices.ThreeDays;
        options.OneDay = choices.OneDay;
        await db.SaveChangesAsync();
        TempData["NotificationMessage"] = "Preferences saved.";
        return RedirectToAction(nameof(Index));
    }
}
