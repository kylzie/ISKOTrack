using ISKOTrack.Models;

namespace ISKOTrack.Services;

public enum ApplyOutcome
{
    Submitted,
    ScholarshipNotFound,
    NoProfile,
    Blocked,
    AlreadyApplied
}

public record ApplyResult(
    ApplyOutcome Outcome,
    ScholarshipApplication? Application = null,
    bool HasRequirements = false,
    string? Message = null);

public enum ChangeOutcome
{
    Changed,
    NotFound,
    Rejected
}

public record ChangeResult(
    ChangeOutcome Outcome,
    ScholarshipApplication? Application = null,
    string? Message = null);

public record DocumentReviewResult(
    ChangeOutcome Outcome,
    int ApplicationId = 0,
    string? Status = null,
    string? Message = null);

public record ApplicationDetails(
    ScholarshipApplication Application,
    List<ApplicationDocument> Documents,
    List<ScholarshipRequirement> Requirements);

// The rules for applying, cancelling and reviewing scholarship applications.
public interface IApplicationService
{
    // studentUserId = null lists every application (admin); otherwise only that student's.
    Task<List<ScholarshipApplication>> GetListAsync(string? studentUserId);

    // studentUserId = null lets an admin open any application; a student only sees their own.
    Task<ApplicationDetails?> GetDetailsAsync(int applicationId, string? studentUserId);

    Task<StudentProfile?> GetProfileAsync(string userId);

    Task<Scholarship?> GetScholarshipWithRequirementsAsync(int scholarshipId);

    // Returns why the student cannot apply, or null when they can.
    Task<string?> CannotApplyReasonAsync(Scholarship scholarship, StudentProfile profile, DateTime today);

    Task<ApplyResult> ApplyAsync(int scholarshipId, string userId, DateTime today);

    Task<ChangeResult> CancelAsync(int applicationId, string userId);

    Task<ChangeResult> UpdateStatusAsync(
        int applicationId,
        string status,
        string? adminRemarks,
        string adminUserId,
        string? detailsUrl);

    // Admin marks an uploaded document Approved, Rejected or Pending.
    Task<DocumentReviewResult> ReviewDocumentAsync(
        int documentId,
        string status,
        string? adminRemarks,
        string? documentsUrl);
}
