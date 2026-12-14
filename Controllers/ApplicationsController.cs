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
    private readonly IWebHostEnvironment _environment;

    public ApplicationsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        IWebHostEnvironment environment)
    {
        _context = context;
        _userManager = userManager;
        _environment = environment;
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

        return View(await SubmissionViewModel(scholarship));
    }

    [Authorize(Roles = "Student")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(int scholarshipId, List<ApplicationUpload>? uploads)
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

        var model = await SubmissionViewModel(scholarship);
        uploads ??= new List<ApplicationUpload>();
        var allowedIds = model.Requirements.Select(r => r.RequirementId).ToHashSet();
        if (uploads.Any(u => !allowedIds.Contains(u.RequirementId)) ||
            uploads.GroupBy(u => u.RequirementId).Any(g => g.Count() > 1))
            return BadRequest("The submitted document list is invalid.");

        var files = uploads.ToDictionary(u => u.RequirementId, u => u.File);
        foreach (var requirement in model.Requirements)
        {
            files.TryGetValue(requirement.RequirementId, out var file);
            if (file == null || file.Length == 0)
            {
                if (requirement.IsRequired)
                    ModelState.AddModelError("", $"{requirement.Name}: Please select a document.");
                continue;
            }

            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            var accepted = new[] { ".pdf", ".jpg", ".png" };
            var configured = (requirement.AllowedFileTypes ?? "")
                .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(value => value.Trim().TrimStart('.').ToLowerInvariant())
                .ToHashSet();
            if (!accepted.Contains(extension) ||
                (configured.Count > 0 && !configured.Contains(extension.TrimStart('.'))))
                ModelState.AddModelError("", $"{requirement.Name}: Select an allowed PDF, JPG, or PNG file.");

            long maximum = Math.Min(requirement.MaxFileSizeBytes ?? 5_242_880, 5_242_880);
            if (file.Length > maximum)
                ModelState.AddModelError("", $"{requirement.Name}: The file exceeds the allowed size.");
            if (Path.GetFileName(file.FileName).Length > 255)
                ModelState.AddModelError("", $"{requirement.Name}: The file name is too long.");

            if (accepted.Contains(extension) && !await HasValidSignature(file, extension))
                ModelState.AddModelError("", $"{requirement.Name}: The document contents do not match its file type.");
        }

        if (!ModelState.IsValid)
            return View(model);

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

        var savedFiles = new List<string>();
        try
        {
            var root = Path.Combine(_environment.ContentRootPath, "App_Data", "application-documents");
            foreach (var requirement in model.Requirements)
            {
                if (!files.TryGetValue(requirement.RequirementId, out var file) ||
                    file == null || file.Length == 0) continue;

                Directory.CreateDirectory(root);
                var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
                var filename = Guid.NewGuid().ToString("N") + extension;
                var fullPath = Path.Combine(root, filename);
                savedFiles.Add(fullPath);
                await using (var stream = new FileStream(fullPath, FileMode.CreateNew))
                    await file.CopyToAsync(stream);

                _context.ApplicationDocuments.Add(new ApplicationDocument
                {
                    Application = application,
                    RequirementId = requirement.RequirementId,
                    OriginalFileName = Path.GetFileName(file.FileName),
                    StoredFilePath = "/private-application-documents/" + filename,
                    ContentType = extension switch
                    {
                        ".pdf" => "application/pdf",
                        ".jpg" => "image/jpeg",
                        _ => "image/png"
                    },
                    FileSizeBytes = file.Length,
                    UploadedAtUtc = DateTime.UtcNow,
                    Status = ApplicationDocumentStatuses.Pending
                });
            }
            _context.Applications.Add(application);
            await _context.QueueStatusAsync(application, scholarship.Title);
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            foreach (var path in savedFiles) System.IO.File.Delete(path);
            if (await _context.Applications.AsNoTracking().AnyAsync(a =>
                a.StudentProfileId == profile.StudentProfileId && a.ScholarshipId == scholarshipId))
            {
                ModelState.AddModelError("", "You already applied for this scholarship.");
                return View(model);
            }
            throw;
        }
        catch
        {
            foreach (var path in savedFiles) System.IO.File.Delete(path);
            throw;
        }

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

    private static async Task<bool> HasValidSignature(IFormFile file, string extension)
    {
        await using var stream = file.OpenReadStream();
        var header = new byte[8];
        var count = await stream.ReadAtLeastAsync(header, 8, throwOnEndOfStream: false);
        return extension switch
        {
            ".pdf" => count >= 5 && header.AsSpan(0, 5).SequenceEqual("%PDF-"u8),
            ".jpg" => count >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => count >= 8 && header.AsSpan().SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            _ => false
        };
    }

    private async Task<ApplicationSubmissionViewModel> SubmissionViewModel(Scholarship scholarship)
    {
        return new ApplicationSubmissionViewModel
        {
            Scholarship = scholarship,
            Requirements = await _context.ScholarshipRequirements.AsNoTracking()
                .Where(r => r.ScholarshipId == scholarship.ScholarshipId)
                .OrderBy(r => r.RequirementId).ToListAsync()
        };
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
