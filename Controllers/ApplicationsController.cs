using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ISKOTrack.Controllers;

[Authorize]
public class ApplicationsController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IApplicationService _applications;

    public ApplicationsController(
        UserManager<ApplicationUser> userManager,
        IApplicationService applications)
    {
        _userManager = userManager;
        _applications = applications;
    }

    public async Task<IActionResult> Index()
    {
        if (!User.IsInRole("Student") && !User.IsInRole("Admin"))
        {
            return Forbid();
        }

        var applications = await _applications.GetListAsync(StudentFilter());

        return View(applications);
    }

    public async Task<IActionResult> Details(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        if (!User.IsInRole("Student") && !User.IsInRole("Admin"))
        {
            return Forbid();
        }

        var details = await _applications.GetDetailsAsync(id.Value, StudentFilter());

        if (details == null)
        {
            return NotFound();
        }

        ViewBag.Documents = details.Documents;
        ViewBag.Requirements = details.Requirements;

        return View(details.Application);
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
            id, status, adminRemarks, CurrentUserId(), Url.Action(nameof(Details), null, new { id }, Request.Scheme));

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

    // Students only see their own applications; admins see everyone's.
    private string? StudentFilter()
    {
        return User.IsInRole("Student") ? CurrentUserId() : null;
    }

    private string CurrentUserId()
    {
        return _userManager.GetUserId(User)
            ?? throw new InvalidOperationException("Current user was not found.");
    }
}
