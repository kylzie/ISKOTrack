using ISKOTrack.Data;
using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Controllers;

[Authorize(Roles = "Admin")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
public class AdminDashboardController : Controller
{
    private readonly ApplicationDbContext _context;

    public AdminDashboardController(
        ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index()
    {
        var today = ScholarshipReminders.PhilippineDate(
            DateTimeOffset.UtcNow);

        var model = new AdminDashboardViewModel
        {
            OpenScholarships =
                await _context.Scholarships.CountAsync(s =>
                    s.PublicationStatus == "Active" && s.Deadline >= today),

            SubmittedApplications =
                await _context.Applications.CountAsync(a =>
                    a.Status == ApplicationStatuses.Submitted),

            UnderReviewApplications =
                await _context.Applications.CountAsync(a =>
                    a.Status == ApplicationStatuses.UnderReview),

            ApprovedStudents =
                await _context.Applications
                    .Where(a =>
                        a.Status == ApplicationStatuses.Approved)
                    .Select(a => a.StudentProfileId)
                    .Distinct()
                    .CountAsync(),

            RecentApplications =
                await _context.Applications
                    .AsNoTracking()
                    .Include(a => a.StudentProfile)
                        .ThenInclude(p => p!.User)
                    .Include(a => a.Scholarship)
                    .OrderByDescending(a => a.SubmittedAtUtc)
                    .ThenByDescending(a => a.ApplicationId)
                    .Take(10)
                    .ToListAsync()
        };

        return View(model);
    }
}
