using ISKOTrack.Data;
using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Controllers;

[Authorize]
public class ApplicationsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;

    public ApplicationsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index()
    {
        var query = _context.Applications
            .AsNoTracking()
            .Include(application => application.StudentProfile)
                .ThenInclude(profile => profile!.User)
            .Include(application => application.Scholarship)
            .AsQueryable();

        if (User.IsInRole("Student"))
        {
            var userId = CurrentUserId();

            query = query.Where(application =>
                application.StudentProfile!.UserId == userId);
        }
        else if (!User.IsInRole("Admin"))
        {
            return Forbid();
        }

        var applications = await query
            .OrderByDescending(application => application.SubmittedAtUtc)
            .ToListAsync();

        return View(applications);
    }

    public async Task<IActionResult> Details(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var query = _context.Applications
            .AsNoTracking()
            .Include(application => application.StudentProfile)
                .ThenInclude(profile => profile!.User)
            .Include(application => application.Scholarship)
            .Include(application => application.StatusHistory)
                .ThenInclude(history => history.ChangedByUser)
            .AsQueryable();

        if (User.IsInRole("Student"))
        {
            var userId = CurrentUserId();

            query = query.Where(application =>
                application.StudentProfile!.UserId == userId);
        }
        else if (!User.IsInRole("Admin"))
        {
            return Forbid();
        }

        var application = await query
            .FirstOrDefaultAsync(item => item.ApplicationId == id);

        if (application == null)
        {
            return NotFound();
        }

        return View(application);
    }

    [Authorize(Roles = "Student")]
    public async Task<IActionResult> Create(int? scholarshipId)
    {
        if (scholarshipId == null)
        {
            return BadRequest("Scholarship ID is required.");
        }

        var scholarship = await _context.Scholarships
            .FirstOrDefaultAsync(item =>
                item.ScholarshipId == scholarshipId);

        if (scholarship == null)
        {
            return NotFound();
        }

        if (scholarship.PublicationStatus != "Active" || ScholarshipReminders.IsClosed(scholarship.Deadline))
        {
            TempData["Error"] = "This scholarship is closed.";
            return RedirectToAction(nameof(Index));
        }

        var profile = await GetStudentProfileAsync();

        if (profile == null)
        {
            TempData["Error"] =
                "Create your student profile first.";

            return RedirectToAction("Index", "StudentProfiles");
        }

        var alreadyApplied = await _context.Applications.AnyAsync(
            application =>
                application.StudentProfileId == profile.StudentProfileId &&
                application.ScholarshipId == scholarship.ScholarshipId);

        if (alreadyApplied)
        {
            TempData["Error"] =
                "You already applied for this scholarship.";

            return RedirectToAction(nameof(Index));
        }

        return View(scholarship);
    }

    [Authorize(Roles = "Student")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(int scholarshipId)
    {
        var scholarship = await _context.Scholarships
            .FirstOrDefaultAsync(item =>
                item.ScholarshipId == scholarshipId);

        if (scholarship == null)
        {
            return NotFound();
        }

        if (scholarship.PublicationStatus != "Active" || ScholarshipReminders.IsClosed(scholarship.Deadline))
        {
            TempData["Error"] = "This scholarship is closed.";
            return RedirectToAction(nameof(Index));
        }

        var profile = await GetStudentProfileAsync();

        if (profile == null)
        {
            TempData["Error"] =
                "Create your student profile first.";

            return RedirectToAction("Index", "StudentProfiles");
        }

        var alreadyApplied = await _context.Applications.AnyAsync(
            application =>
                application.StudentProfileId == profile.StudentProfileId &&
                application.ScholarshipId == scholarship.ScholarshipId);

        if (alreadyApplied)
        {
            ModelState.AddModelError(
                "",
                "You already applied for this scholarship.");
        }

        if (!ModelState.IsValid)
        {
            return View(scholarship);
        }

        var application = new ScholarshipApplication
        {
            StudentProfileId = profile.StudentProfileId,
            ScholarshipId = scholarship.ScholarshipId,
            SubmittedAtUtc = DateTime.UtcNow,
            Status = ApplicationStatuses.Submitted
        };

        application.StatusHistory.Add(new ApplicationStatusHistory
        {
            ChangedByUserId = CurrentUserId(),
            Status = ApplicationStatuses.Submitted,
            ChangedAtUtc = DateTime.UtcNow,
            Remarks = "Application submitted by student."
        });

        _context.Applications.Add(application);
        await _context.QueueStatusAsync(application, scholarship.Title);
        await _context.SaveChangesAsync();

        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(
        int id,
        string status,
        string? adminRemarks)
    {
        if (!ApplicationStatuses.IsValid(status))
        {
            return BadRequest("Invalid application status.");
        }

        var application = await _context.Applications
            .Include(item => item.Scholarship)
            .FirstOrDefaultAsync(item =>
                item.ApplicationId == id);

        if (application == null)
        {
            return NotFound();
        }

        var newStatus = ApplicationStatuses.Normalize(status);
        adminRemarks = adminRemarks?.Trim();
        if (adminRemarks?.Length > 1000 ||
            (newStatus == ApplicationStatuses.Rejected && string.IsNullOrWhiteSpace(adminRemarks)))
        {
            TempData["Error"] = "Enter remarks for a rejection. Remarks can contain up to 1,000 characters.";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (application.Status == newStatus && application.AdminRemarks == adminRemarks)
            return RedirectToAction(nameof(Details), new { id });

        application.Status = newStatus;
        application.AdminRemarks = adminRemarks;
        await _context.QueueStatusAsync(application, application.Scholarship!.Title);

        _context.ApplicationStatusHistory.Add(
            new ApplicationStatusHistory
            {
                ApplicationId = id,
                ChangedByUserId = CurrentUserId(),
                Status = newStatus,
                ChangedAtUtc = DateTime.UtcNow,
                Remarks = adminRemarks
            });

        await _context.SaveChangesAsync();

        return RedirectToAction(nameof(Details), new { id });
    }

    private string CurrentUserId()
    {
        return _userManager.GetUserId(User)
            ?? throw new InvalidOperationException(
                "Current user was not found.");
    }

    private async Task<StudentProfile?> GetStudentProfileAsync()
    {
        var userId = CurrentUserId();

        return await _context.StudentProfiles
            .FirstOrDefaultAsync(profile =>
                profile.UserId == userId);
    }
}
