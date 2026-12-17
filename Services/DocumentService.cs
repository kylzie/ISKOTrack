using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Services;

public class DocumentService : IDocumentService
{
    private readonly ApplicationDbContext _context;
    private readonly IFileStore _files;

    public DocumentService(ApplicationDbContext context, IFileStore files)
    {
        _context = context;
        _files = files;
    }

    public Task<ScholarshipApplication?> GetApplicationAsync(int applicationId)
    {
        return _context.Applications
            .Include(item => item.Scholarship)
            .Include(item => item.StudentProfile)
                .ThenInclude(profile => profile!.User)
            .FirstOrDefaultAsync(item => item.ApplicationId == applicationId);
    }

    public async Task<ApplicationDocumentsViewModel> GetDocumentsPageAsync(ScholarshipApplication application)
    {
        var requirements = await _context.ScholarshipRequirements
            .AsNoTracking()
            .Where(requirement => requirement.ScholarshipId == application.ScholarshipId)
            .OrderBy(requirement => requirement.Name)
            .ToListAsync();

        var documents = await _context.ApplicationDocuments
            .AsNoTracking()
            .Include(document => document.Requirement)
            .Where(document => document.ApplicationId == application.ApplicationId)
            .OrderBy(document => document.Requirement!.Name)
            .ToListAsync();

        return new ApplicationDocumentsViewModel
        {
            Application = application,
            Requirements = requirements,
            Documents = documents
        };
    }

    public Task<ApplicationDocument?> GetDocumentAsync(int documentId)
    {
        return _context.ApplicationDocuments
            .Include(item => item.Application)
                .ThenInclude(application => application!.StudentProfile)
            .FirstOrDefaultAsync(item => item.ApplicationDocumentId == documentId);
    }

    public async Task<int?> GetApplicationIdAsync(int documentId)
    {
        return await _context.ApplicationDocuments
            .Where(item => item.ApplicationDocumentId == documentId)
            .Select(item => (int?)item.ApplicationId)
            .FirstOrDefaultAsync();
    }

    public async Task<ChangeResult> UploadAsync(
        ScholarshipApplication application,
        int requirementId,
        IFormFile? file)
    {
        var requirement = await _context.ScholarshipRequirements
            .FirstOrDefaultAsync(item =>
                item.RequirementId == requirementId &&
                item.ScholarshipId == application.ScholarshipId);

        if (requirement == null)
        {
            return new ChangeResult(ChangeOutcome.NotFound);
        }

        if (!application.IsPending)
        {
            return new ChangeResult(ChangeOutcome.Rejected, application,
                "Documents can only be changed while the application is Pending.");
        }

        var validationError = await UploadRules.ValidateAsync(file, requirement);

        if (validationError != null)
        {
            return new ChangeResult(ChangeOutcome.Rejected, application, validationError);
        }

        var existingDocument = await _context.ApplicationDocuments
            .FirstOrDefaultAsync(document =>
                document.ApplicationId == application.ApplicationId &&
                document.RequirementId == requirementId);

        if (existingDocument != null &&
            existingDocument.Status != ApplicationDocumentStatuses.Pending)
        {
            return new ChangeResult(ChangeOutcome.Rejected, application,
                "This document can no longer be replaced.");
        }

        string savedPath;
        await using (var content = file!.OpenReadStream())
        {
            savedPath = await _files.SaveAsync(content, file.FileName, application.ApplicationId);
        }

        var oldPath = existingDocument?.StoredFilePath;
        var document = existingDocument ?? new ApplicationDocument
        {
            ApplicationId = application.ApplicationId,
            RequirementId = requirementId
        };

        document.OriginalFileName = Path.GetFileName(file.FileName);
        document.StoredFilePath = savedPath;
        document.ContentType = UploadRules.ContentTypeFor(file.FileName);
        document.FileSizeBytes = file.Length;
        document.UploadedAtUtc = DateTime.UtcNow;
        document.Status = ApplicationDocumentStatuses.Pending;
        document.AdminRemarks = null;

        if (existingDocument == null)
        {
            _context.ApplicationDocuments.Add(document);
        }

        try
        {
            await _context.SaveChangesAsync();
        }
        catch
        {
            // Do not leave an orphan file behind if the database save fails.
            _files.Delete(savedPath);
            throw;
        }

        _files.Delete(oldPath);

        return new ChangeResult(ChangeOutcome.Changed, application);
    }

    public async Task<ChangeResult> DeleteAsync(ApplicationDocument document)
    {
        if (document.Status != ApplicationDocumentStatuses.Pending ||
            document.Application == null ||
            !document.Application.IsPending)
        {
            return new ChangeResult(ChangeOutcome.Rejected, document.Application,
                "Only pending documents of a pending application can be deleted.");
        }

        var storedPath = document.StoredFilePath;

        _context.ApplicationDocuments.Remove(document);
        await _context.SaveChangesAsync();

        _files.Delete(storedPath);

        return new ChangeResult(ChangeOutcome.Changed, document.Application);
    }

    public string? GetPhysicalPath(ApplicationDocument document)
    {
        return _files.GetPhysicalPath(document.StoredFilePath);
    }
}
