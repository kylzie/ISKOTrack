using ISKOTrack.Models;
using Microsoft.AspNetCore.Http;

namespace ISKOTrack.Services;

// Uploading, listing and deleting the documents attached to an application.
public interface IDocumentService
{
    // The application with its student profile, user and scholarship, or null.
    Task<ScholarshipApplication?> GetApplicationAsync(int applicationId);

    Task<ApplicationDocumentsViewModel> GetDocumentsPageAsync(ScholarshipApplication application);

    // The document with its application and student profile, or null.
    Task<ApplicationDocument?> GetDocumentAsync(int documentId);

    Task<int?> GetApplicationIdAsync(int documentId);

    // Saves or replaces the file for one requirement. NotFound means the requirement
    // does not belong to this application's scholarship.
    Task<ChangeResult> UploadAsync(ScholarshipApplication application, int requirementId, IFormFile? file);

    Task<ChangeResult> DeleteAsync(ApplicationDocument document);

    string? GetPhysicalPath(ApplicationDocument document);
}
