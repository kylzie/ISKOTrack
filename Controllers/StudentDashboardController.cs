using System.Security.Claims;
using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Controllers;

[Authorize(Roles = "Student")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class StudentDashboardController : Controller
{
    private readonly ApplicationDbContext _context;

    public StudentDashboardController(
        ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index()
    {
        var userId = User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (userId == null)
        {
            return Challenge();
        }

        var profile = await _context.StudentProfiles
            .AsNoTracking()
            .Include(p => p.User)
            .SingleOrDefaultAsync(p => p.UserId == userId);

        var model = new StudentDashboardViewModel
        {
            Profile = profile,

            SavedCount = await _context.SavedScholarships
                .CountAsync(s => s.UserId == userId),

            RecentAnnouncements = await _context.Announcements
                .AsNoTracking()
                .OrderByDescending(a => a.PostedAtUtc)
                .ThenByDescending(a => a.AnnouncementId)
                .Take(5)
                .ToListAsync()
        };

        if (profile != null)
        {
            var applications = _context.Applications
                .AsNoTracking()
                .Where(a =>
                    a.StudentProfileId ==
                    profile.StudentProfileId);

            model.ApplicationCount =
                await applications.CountAsync();

            model.RecentApplications = await applications
                .Include(a => a.Scholarship)
                .OrderByDescending(a => a.SubmittedAtUtc)
                .ThenByDescending(a => a.ApplicationId)
                .Take(5)
                .ToListAsync();

            model.UnreadCount =
                await _context.Notifications.CountAsync(n =>
                    n.StudentProfileId ==
                        profile.StudentProfileId &&
                    n.ReadAtUtc == null);
        }

        return View(model);
    }
}