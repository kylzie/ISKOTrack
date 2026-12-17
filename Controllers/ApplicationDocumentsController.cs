using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ISKOTrack.Controllers;

[Authorize]
public class ApplicationDocumentsController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IDocumentService _documents;
    private readonly IApplicationService _applications;

    public ApplicationDocumentsController(
        UserManager<ApplicationUser> userManager,
        IDocumentService documents,
        IApplicationService applications)
    {
        _userManager = userManager;
        _documents = documents;
        _applications = applications;
    }

    public async Task<IActionResult> Index(int applicationId)
    {
        var application = await _documents.GetApplicationAsync(applicationId);

        if (application == null)
        {
            return NotFound();
        }

        if (!CanViewApplication(application))
        {
            return Forbid();
        }

        return View(await _documents.GetDocumentsPageAsync(application));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Student")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> Upload(
        int applicationId,
        int requirementId,
        IFormFile? file)
    {
        var application = await _documents.GetApplicationAsync(applicationId);

        if (application == null)
        {
            return NotFound();
        }

        if (!CanViewApplication(application))
        {
            return Forbid();
        }

        var result = await _documents.UploadAsync(application, requirementId, file);

        switch (result.Outcome)
        {
            case ChangeOutcome.NotFound:
                return NotFound();

            case ChangeOutcome.Rejected:
                TempData["Error"] = result.Message;
                break;

            default:
                TempData["Success"] = "Document uploaded successfully.";
                break;
        }

        return RedirectToAction(nameof(Index), new { applicationId });
    }

    [HttpGet]
    public async Task<IActionResult> Download(int id, bool preview = false)
    {
        var document = await _documents.GetDocumentAsync(id);

        if (document == null || document.Application == null)
        {
            return NotFound();
        }

        if (!CanViewApplication(document.Application))
        {
            return Forbid();
        }

        var physicalPath = _documents.GetPhysicalPath(document);

        if (physicalPath == null || !System.IO.File.Exists(physicalPath))
        {
            return NotFound();
        }

        Response.Headers["X-Content-Type-Options"] = "nosniff";

        return preview
            ? PhysicalFile(physicalPath, document.ContentType)
            : PhysicalFile(physicalPath, document.ContentType, document.OriginalFileName);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Student")]
    public async Task<IActionResult> Delete(int id)
    {
        var document = await _documents.GetDocumentAsync(id);

        if (document == null || document.Application == null)
        {
            return NotFound();
        }

        if (!CanViewApplication(document.Application))
        {
            return Forbid();
        }

        var applicationId = document.ApplicationId;
        var result = await _documents.DeleteAsync(document);

        if (result.Outcome == ChangeOutcome.Rejected)
        {
            TempData["Error"] = result.Message;
        }

        return RedirectToAction(nameof(Index), new { applicationId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Review(
        int id,
        string status,
        string? adminRemarks)
    {
        if (!ApplicationDocumentStatuses.IsValid(status))
        {
            return BadRequest("Invalid document status.");
        }

        var applicationId = await _documents.GetApplicationIdAsync(id);

        if (applicationId == null)
        {
            return NotFound();
        }

        var result = await _applications.ReviewDocumentAsync(
            id,
            status,
            adminRemarks,
            Url.Action(nameof(Index), new { applicationId }));

        if (result.Outcome == ChangeOutcome.NotFound)
        {
            return NotFound();
        }

        if (result.Outcome == ChangeOutcome.Rejected)
        {
            TempData["Error"] = result.Message;
        }
        else
        {
            TempData["Success"] = "Document marked " + result.Status + ".";
        }

        return RedirectToAction(nameof(Index), new { applicationId = result.ApplicationId });
    }

    private string CurrentUserId()
    {
        return _userManager.GetUserId(User)
            ?? throw new InvalidOperationException("Current user was not found.");
    }

    // Admins can open any application; students only their own.
    private bool CanViewApplication(ScholarshipApplication application)
    {
        if (User.IsInRole("Admin"))
        {
            return true;
        }

        if (!User.IsInRole("Student"))
        {
            return false;
        }

        return application.StudentProfile != null &&
               application.StudentProfile.UserId == CurrentUserId();
    }
}
