using ISKOTrack.Data;
using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Controllers;

[Authorize]
public class ApplicationDocumentsController : Controller
{
    private const long MaximumFileSizeBytes = 5_242_880;

    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IWebHostEnvironment _environment;

    public ApplicationDocumentsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        IWebHostEnvironment environment)
    {
        _context = context;
        _userManager = userManager;
        _environment = environment;
    }

    public async Task<IActionResult> Index(int applicationId)
    {
        var application = await _context.Applications
            .AsNoTracking()
            .Include(item => item.Scholarship)
            .Include(item => item.StudentProfile)
            .ThenInclude(profile => profile!.User)
            .FirstOrDefaultAsync(item =>
                item.ApplicationId == applicationId);

        if (application == null)
        {
            return NotFound();
        }

        if (!CanViewApplication(application))
        {
            return Forbid();
        }

        var requirements = await _context.ScholarshipRequirements
            .AsNoTracking()
            .Where(requirement =>
                requirement.ScholarshipId ==
                application.ScholarshipId)
            .OrderBy(requirement => requirement.Name)
            .ToListAsync();

        var documents = await _context.ApplicationDocuments
            .AsNoTracking()
            .Include(document => document.Requirement)
            .Where(document =>
                document.ApplicationId == applicationId)
            .OrderBy(document => document.Requirement!.Name)
            .ToListAsync();

        var model = new ApplicationDocumentsViewModel
        {
            Application = application,
            Requirements = requirements,
            Documents = documents
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Student")]
    public async Task<IActionResult> Upload(
        int applicationId,
        int requirementId,
        IFormFile? file)
    {
        var application = await _context.Applications
            .Include(item => item.StudentProfile)
            .FirstOrDefaultAsync(item =>
                item.ApplicationId == applicationId);

        if (application == null)
        {
            return NotFound();
        }

        if (!CanViewApplication(application))
        {
            return Forbid();
        }

        var requirement =
            await _context.ScholarshipRequirements
                .FirstOrDefaultAsync(item =>
                    item.RequirementId == requirementId &&
                    item.ScholarshipId ==
                        application.ScholarshipId);

        if (requirement == null)
        {
            return NotFound();
        }

        var validationError =
            ValidateFile(file, requirement);

        if (validationError != null)
        {
            TempData["Error"] = validationError;

            return RedirectToAction(
                nameof(Index),
                new { applicationId });
        }

        var existingDocument =
            await _context.ApplicationDocuments
                .FirstOrDefaultAsync(document =>
                    document.ApplicationId == applicationId &&
                    document.RequirementId == requirementId);

        if (existingDocument != null &&
            existingDocument.Status !=
                ApplicationDocumentStatuses.Pending)
        {
            TempData["Error"] =
                "This document can no longer be replaced.";

            return RedirectToAction(
                nameof(Index),
                new { applicationId });
        }

        var savedPath = await SaveFileAsync(file!);

        var oldPath =
            existingDocument?.StoredFilePath;

        if (existingDocument == null)
        {
            _context.ApplicationDocuments.Add(
                new ApplicationDocument
                {
                    ApplicationId = applicationId,
                    RequirementId = requirementId,
                    OriginalFileName =
                        Path.GetFileName(file!.FileName),
                    StoredFilePath = savedPath,
                    ContentType = file.ContentType,
                    FileSizeBytes = file.Length,
                    UploadedAtUtc = DateTime.UtcNow,
                    Status =
                        ApplicationDocumentStatuses.Pending
                });
        }
        else
        {
            existingDocument.OriginalFileName =
                Path.GetFileName(file!.FileName);

            existingDocument.StoredFilePath =
                savedPath;

            existingDocument.ContentType =
                file.ContentType;

            existingDocument.FileSizeBytes =
                file.Length;

            existingDocument.UploadedAtUtc =
                DateTime.UtcNow;

            existingDocument.Status =
                ApplicationDocumentStatuses.Pending;

            existingDocument.AdminRemarks = null;
        }

        try
        {
            await _context.SaveChangesAsync();

            DeleteStoredFile(oldPath);

            TempData["Message"] =
                "Document uploaded successfully.";
        }
        catch
        {
            DeleteStoredFile(savedPath);
            throw;
        }

        return RedirectToAction(
            nameof(Index),
            new { applicationId });
    }

    [HttpGet]
    public async Task<IActionResult> Download(int id)
    {
        var document = await _context.ApplicationDocuments
            .AsNoTracking()
            .Include(item => item.Application)
            .ThenInclude(application =>
                application!.StudentProfile)
            .FirstOrDefaultAsync(item =>
                item.ApplicationDocumentId == id);

        if (document == null ||
            document.Application == null)
        {
            return NotFound();
        }

        if (!CanViewApplication(document.Application))
        {
            return Forbid();
        }

        var physicalPath =
            GetPhysicalFilePath(
                document.StoredFilePath);

        if (physicalPath == null ||
            !System.IO.File.Exists(physicalPath))
        {
            return NotFound();
        }

        return PhysicalFile(
            physicalPath,
            document.ContentType,
            document.OriginalFileName);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Student")]
    public async Task<IActionResult> Delete(int id)
    {
        var document = await _context.ApplicationDocuments
            .Include(item => item.Application)
            .ThenInclude(application =>
                application!.StudentProfile)
            .FirstOrDefaultAsync(item =>
                item.ApplicationDocumentId == id);

        if (document == null ||
            document.Application == null)
        {
            return NotFound();
        }

        if (!CanViewApplication(document.Application))
        {
            return Forbid();
        }

        if (document.Status !=
            ApplicationDocumentStatuses.Pending)
        {
            TempData["Error"] =
                "Only pending documents can be deleted.";

            return RedirectToAction(
                nameof(Index),
                new
                {
                    applicationId =
                        document.ApplicationId
                });
        }

        var applicationId = document.ApplicationId;
        var storedPath = document.StoredFilePath;

        _context.ApplicationDocuments.Remove(document);
        await _context.SaveChangesAsync();

        DeleteStoredFile(storedPath);

        return RedirectToAction(
            nameof(Index),
            new { applicationId });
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

        var document = await _context.ApplicationDocuments
            .Include(item => item.Application)
                .ThenInclude(app => app!.Scholarship)
            .Include(item => item.Requirement)
            .FirstOrDefaultAsync(item =>
                item.ApplicationDocumentId == id);

        if (document == null ||
            document.Application == null)
        {
            return NotFound();
        }

        var normalizedStatus =
            ApplicationDocumentStatuses.Normalize(status);

        if (normalizedStatus ==
                ApplicationDocumentStatuses.Rejected &&
            string.IsNullOrWhiteSpace(adminRemarks))
        {
            TempData["Error"] =
                "Remarks are required when rejecting a document.";

            return RedirectToAction(
                nameof(Index),
                new
                {
                    applicationId =
                        document.ApplicationId
                });
        }

        adminRemarks = adminRemarks?.Trim();
        if (adminRemarks?.Length > 1000)
        {
            TempData["Error"] = "Remarks can contain up to 1,000 characters.";
            return RedirectToAction(nameof(Index), new { applicationId = document.ApplicationId });
        }
        if (document.Status == normalizedStatus && document.AdminRemarks == adminRemarks)
            return RedirectToAction(nameof(Index), new { applicationId = document.ApplicationId });

        document.Status = normalizedStatus;
        document.AdminRemarks = adminRemarks;
        await _context.QueueStatusAsync(document.Application, document.Application.Scholarship!.Title, document);

        await _context.SaveChangesAsync();

        return RedirectToAction(
            nameof(Index),
            new
            {
                applicationId =
                    document.ApplicationId
            });
    }

    private string CurrentUserId()
    {
        return _userManager.GetUserId(User)
            ?? throw new InvalidOperationException(
                "Current user was not found.");
    }

    private bool CanViewApplication(
        ScholarshipApplication application)
    {
        if (User.IsInRole("Admin"))
        {
            return true;
        }

        if (!User.IsInRole("Student"))
        {
            return false;
        }

        var userId = CurrentUserId();

        return application.StudentProfile != null &&
               application.StudentProfile.UserId == userId;
    }

    private static string? ValidateFile(
        IFormFile? file,
        ScholarshipRequirement requirement)
    {
        if (file == null || file.Length == 0)
        {
            return "Please select a document.";
        }

        var extension = Path.GetExtension(
            file.FileName).ToLowerInvariant();

        var allowedExtensions =
            ParseAllowedExtensions(
                requirement.AllowedFileTypes);

        if (!allowedExtensions.Contains(extension))
        {
            return "The selected file type is not allowed.";
        }

        var maximumSize =
            requirement.MaxFileSizeBytes
            ?? MaximumFileSizeBytes;

        maximumSize = Math.Min(
            maximumSize,
            MaximumFileSizeBytes);

        if (file.Length > maximumSize)
        {
            return "The document must not exceed 5 MB.";
        }

        return null;
    }

    private static HashSet<string>
        ParseAllowedExtensions(
            string? allowedFileTypes)
    {
        if (string.IsNullOrWhiteSpace(
                allowedFileTypes))
        {
            return new HashSet<string>(
                new[]
                {
                    ".pdf",
                    ".jpg",
                    ".jpeg",
                    ".png"
                },
                StringComparer.OrdinalIgnoreCase);
        }

        var values = allowedFileTypes
            .Split(
                new[] { ',', ';', ' ' },
                StringSplitOptions.RemoveEmptyEntries)
            .Select(value =>
            {
                var normalized =
                    value.Trim().ToLowerInvariant();

                return normalized.StartsWith(".")
                    ? normalized
                    : "." + normalized;
            });

        return values.ToHashSet(
            StringComparer.OrdinalIgnoreCase);
    }

    private async Task<string> SaveFileAsync(IFormFile file)
    {
        var folder = Path.Combine(
            _environment.ContentRootPath,
            "App_Data",
            "application-documents");

        Directory.CreateDirectory(folder);

        var extension = Path.GetExtension(
            file.FileName).ToLowerInvariant();

        var fileName =
            $"{Guid.NewGuid():N}{extension}";

        var physicalPath =
            Path.Combine(folder, fileName);

        await using var stream =
            new FileStream(
                physicalPath,
                FileMode.Create);

        await file.CopyToAsync(stream);

        return $"/private-application-documents/{fileName}";
    }

    private string? GetPhysicalFilePath(
        string storedFilePath)
    {
        const string privatePrefix = "/private-application-documents/";
        if (storedFilePath.StartsWith(privatePrefix, StringComparison.Ordinal))
        {
            var name = storedFilePath.Substring(privatePrefix.Length);
            if (string.IsNullOrEmpty(name) || name != Path.GetFileName(name) ||
                name.Contains('/') || name.Contains('\\'))
                return null;
            return Path.Combine(_environment.ContentRootPath, "App_Data", "application-documents", name);
        }

        var webRoot =
            Path.GetFullPath(
                _environment.WebRootPath +
                Path.DirectorySeparatorChar);

        var relativePath =
            storedFilePath
                .TrimStart('/')
                .Replace(
                    '/',
                    Path.DirectorySeparatorChar);

        var physicalPath =
            Path.GetFullPath(
                Path.Combine(
                    _environment.WebRootPath,
                    relativePath));

        if (!physicalPath.StartsWith(
                webRoot,
                StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return physicalPath;
    }

    private void DeleteStoredFile(
        string? storedFilePath)
    {
        if (string.IsNullOrWhiteSpace(
                storedFilePath))
        {
            return;
        }

        var physicalPath =
            GetPhysicalFilePath(storedFilePath);

        if (physicalPath != null &&
            System.IO.File.Exists(physicalPath))
        {
            System.IO.File.Delete(physicalPath);
        }
    }
}
