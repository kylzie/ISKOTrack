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
    private readonly IApplicationService _applications;

    public ApplicationsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        IApplicationService applications)
    {
        _context = context;
        _userManager = userManager;
        _applications = applications;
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
            .AsSplitQuery()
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

        ViewBag.Documents = await _context.ApplicationDocuments
            .AsNoTracking()
            .Where(document => document.ApplicationId == application.ApplicationId)
            .ToListAsync();

        ViewBag.Requirements = await _context.ScholarshipRequirements
            .AsNoTracking()
            .Where(requirement => requirement.ScholarshipId == application.ScholarshipId)
            .ToListAsync();

        return View(application);
    }

    [Authorize(Roles = "Student")]
    public async Task<IActionResult> Create(int? scholarshipId)
    {
        if (scholarshipId == null)
        {
            return BadRequest("Scholarship ID is required.");
        }

        var scholarship = await _applications.GetScholarshipWithRequirementsAsync(scholarshipId.Value);

        if (scholarship == null)
        {
            return NotFound();
        }

        var profile = await _applications.GetProfileAsync(CurrentUserId());

        if (profile == null)
        {
            TempData["Error"] = "Create your student profile first.";

            return RedirectToAction("Index", "StudentProfiles");
        }

        var blocked = await _applications.CannotApplyReasonAsync(scholarship, profile, DateTime.Today);

        if (blocked != null)
        {
            TempData["Error"] = blocked;

            return RedirectToAction("Details", "Scholarships", new { id = scholarship.ScholarshipId });
        }

        return View(scholarship);
    }

    [Authorize(Roles = "Student")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(int scholarshipId)
    {
        var result = await _applications.ApplyAsync(scholarshipId, CurrentUserId(), DateTime.Today);

        switch (result.Outcome)
        {
            case ApplyOutcome.ScholarshipNotFound:
                return NotFound();

            case ApplyOutcome.NoProfile:
                TempData["Error"] = result.Message;
                return RedirectToAction("Index", "StudentProfiles");

            case ApplyOutcome.Blocked:
                TempData["Error"] = result.Message;
                return RedirectToAction("Details", "Scholarships", new { id = scholarshipId });

            case ApplyOutcome.AlreadyApplied:
                TempData["Error"] = result.Message;
                return RedirectToAction(nameof(Index));
        }

        var application = result.Application!;

        TempData["Success"] = result.HasRequirements
            ? "Application " + application.ReferenceNo + " submitted. Now upload your documents."
            : "Application " + application.ReferenceNo + " submitted.";

        return result.HasRequirements
            ? RedirectToAction("Index", "ApplicationDocuments", new { applicationId = application.ApplicationId })
            : RedirectToAction(nameof(Details), new { id = application.ApplicationId });
    }

    [Authorize(Roles = "Student")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        var result = await _applications.CancelAsync(id, CurrentUserId());

        switch (result.Outcome)
        {
            case ChangeOutcome.NotFound:
                return NotFound();

            case ChangeOutcome.Rejected:
                TempData["Error"] = result.Message;
                return RedirectToAction(nameof(Details), new { id });
        }

        TempData["Success"] = "Application " + result.Application!.ReferenceNo + " was cancelled.";

        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(int id, string status, string? adminRemarks)
    {
        if (!ApplicationStatuses.IsValid(status))
        {
            return BadRequest("Invalid application status.");
        }

        var result = await _applications.UpdateStatusAsync(
            id, status, adminRemarks, CurrentUserId(), Url.Action(nameof(Details), new { id }));

        switch (result.Outcome)
        {
            case ChangeOutcome.NotFound:
                return NotFound();

            case ChangeOutcome.Rejected:
                TempData["Error"] = result.Message;
                return RedirectToAction(nameof(Details), new { id });
        }

        TempData["Success"] = "Application status updated.";

        return RedirectToAction(nameof(Details), new { id });
    }

    private string CurrentUserId()
    {
        return _userManager.GetUserId(User)
            ?? throw new InvalidOperationException("Current user was not found.");
    }
}
