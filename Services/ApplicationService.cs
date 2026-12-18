using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Services;

public class ApplicationService : IApplicationService
{
    private readonly ApplicationDbContext _context;
    private readonly NotificationService _notifications;
    private readonly IMailNotifier? _mail;

    public ApplicationService(
        ApplicationDbContext context,
        NotificationService notifications,
        IMailNotifier? mail = null)
    {
        _context = context;
        _notifications = notifications;
        _mail = mail;
    }

    public Task<List<ScholarshipApplication>> GetListAsync(string? studentUserId)
    {
        var query = _context.Applications
            .AsNoTracking()
            .Include(application => application.StudentProfile)
                .ThenInclude(profile => profile!.User)
            .Include(application => application.Scholarship)
            .AsQueryable();

        if (studentUserId != null)
        {
            query = query.Where(application =>
                application.StudentProfile!.UserId == studentUserId);
        }

        return query
            .OrderByDescending(application => application.SubmittedAtUtc)
            .ToListAsync();
    }

    public async Task<ApplicationDetails?> GetDetailsAsync(int applicationId, string? studentUserId)
    {
        var query = _context.Applications
            .AsNoTracking()
            .Include(application => application.StudentProfile)
                .ThenInclude(profile => profile!.User)
            .Include(application => application.Scholarship)
            .Include(application => application.StatusHistory)
                .ThenInclude(history => history.ChangedByUser)
            .AsSplitQuery()
            .AsQueryable();

        if (studentUserId != null)
        {
            query = query.Where(application =>
                application.StudentProfile!.UserId == studentUserId);
        }

        var application = await query
            .FirstOrDefaultAsync(item => item.ApplicationId == applicationId);

        if (application == null)
        {
            return null;
        }

        var documents = await _context.ApplicationDocuments
            .AsNoTracking()
            .Where(document => document.ApplicationId == application.ApplicationId)
            .ToListAsync();

        var requirements = await _context.ScholarshipRequirements
            .AsNoTracking()
            .Where(requirement => requirement.ScholarshipId == application.ScholarshipId)
            .ToListAsync();

        return new ApplicationDetails(application, documents, requirements);
    }

    public Task<StudentProfile?> GetProfileAsync(string userId)
    {
        return _context.StudentProfiles
            .FirstOrDefaultAsync(profile => profile.UserId == userId);
    }

    public Task<Scholarship?> GetScholarshipWithRequirementsAsync(int scholarshipId)
    {
        return _context.Scholarships
            .Include(item => item.Requirements)
            .FirstOrDefaultAsync(item => item.ScholarshipId == scholarshipId);
    }

    public async Task<string?> CannotApplyReasonAsync(
        Scholarship scholarship,
        StudentProfile profile,
        DateTime today)
    {
        var verification = await _context.Users
            .Where(user => user.Id == profile.UserId)
            .Select(user => user.VerificationStatus)
            .FirstOrDefaultAsync();
        if (verification == StudentVerification.Pending)
        {
            return "An admin still has to verify that you are enrolled. You can apply once your account is verified.";
        }

        if (verification == StudentVerification.Rejected)
        {
            return "Your enrollment could not be verified. Please contact the scholarship office.";
        }

        if (profile.EnrollmentStatus == "Not Enrolled")
        {
            return "You cannot apply while your enrollment status is set to Not Enrolled. Update your Student Profile to Enrolled or Leave of Absence (LOA) first.";
        }

        if (!scholarship.IsPublished)
        {
            return "This scholarship is not open for applications.";
        }

        if (!scholarship.HasOpened(today))
        {
            return "Applications open on "
                + scholarship.OpensAtUtc!.Value.ToString("MMMM d, yyyy")
                + ".";
        }

        if (scholarship.IsClosed(today))
        {
            return "The deadline for this scholarship has passed.";
        }

        var existing = await _context.Applications
            .AsNoTracking()
            .Where(item =>
                item.StudentProfileId == profile.StudentProfileId &&
                item.ScholarshipId == scholarship.ScholarshipId)
            .Select(item => item.Status)
            .FirstOrDefaultAsync();

        if (existing != null && existing != ApplicationStatuses.Withdrawn)
        {
            return "You already applied for this scholarship.";
        }

        var matches = await EligibilityMatcher.LoadAsync(
            _context,
            profile.UserId,
            new[] { scholarship.ScholarshipId });

        var match = matches.For(scholarship.ScholarshipId);

        if (match != null && match.Level == MatchLevel.NotEligible)
        {
            return "You do not meet a required rule for this scholarship.";
        }

        return null;
    }

    public async Task<ApplyResult> ApplyAsync(int scholarshipId, string userId, DateTime today)
    {
        var scholarship = await GetScholarshipWithRequirementsAsync(scholarshipId);

        if (scholarship == null)
        {
            return new ApplyResult(ApplyOutcome.ScholarshipNotFound);
        }

        var profile = await GetProfileAsync(userId);

        if (profile == null)
        {
            return new ApplyResult(ApplyOutcome.NoProfile, Message: "Create your student profile first.");
        }

        var blocked = await CannotApplyReasonAsync(scholarship, profile, today);

        if (blocked != null)
        {
            return new ApplyResult(ApplyOutcome.Blocked, Message: blocked);
        }

        // A withdrawn application is reused, so the student can apply again.
        var application = await _context.Applications
            .FirstOrDefaultAsync(item =>
                item.StudentProfileId == profile.StudentProfileId &&
                item.ScholarshipId == scholarship.ScholarshipId);

        var again = application != null;

        if (application == null)
        {
            application = new ScholarshipApplication
            {
                StudentProfileId = profile.StudentProfileId,
                ScholarshipId = scholarship.ScholarshipId
            };

            _context.Applications.Add(application);
        }

        application.SubmittedAtUtc = DateTime.UtcNow;
        application.Status = ApplicationStatuses.Submitted;
        application.AdminRemarks = null;

        application.StatusHistory.Add(new ApplicationStatusHistory
        {
            ChangedByUserId = userId,
            Status = ApplicationStatuses.Submitted,
            ChangedAtUtc = DateTime.UtcNow,
            Remarks = again
                ? "Application submitted again by student."
                : "Application submitted by student."
        });

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Two submissions at the same moment: the unique index lets only one through.
            return new ApplyResult(ApplyOutcome.AlreadyApplied, Message: "You already applied for this scholarship.");
        }

        return new ApplyResult(
            ApplyOutcome.Submitted,
            application,
            scholarship.Requirements.Count > 0);
    }

    public async Task<ChangeResult> CancelAsync(int applicationId, string userId)
    {
        var application = await _context.Applications
            .Include(item => item.StudentProfile)
            .FirstOrDefaultAsync(item =>
                item.ApplicationId == applicationId &&
                item.StudentProfile!.UserId == userId);

        if (application == null)
        {
            return new ChangeResult(ChangeOutcome.NotFound);
        }

        if (!application.IsPending)
        {
            return new ChangeResult(ChangeOutcome.Rejected, application,
                "Only a Pending application can be cancelled.");
        }

        application.Status = ApplicationStatuses.Withdrawn;

        _context.ApplicationStatusHistory.Add(new ApplicationStatusHistory
        {
            ApplicationId = application.ApplicationId,
            ChangedByUserId = userId,
            Status = ApplicationStatuses.Withdrawn,
            ChangedAtUtc = DateTime.UtcNow,
            Remarks = "Application cancelled by student."
        });

        await _context.SaveChangesAsync();

        return new ChangeResult(ChangeOutcome.Changed, application);
    }

    public async Task<ChangeResult> UpdateStatusAsync(
        int applicationId,
        string status,
        string? adminRemarks,
        string adminUserId,
        string? detailsUrl)
    {
        if (!ApplicationStatuses.IsValid(status))
        {
            return new ChangeResult(ChangeOutcome.Rejected, Message: "Invalid application status.");
        }

        var application = await _context.Applications
            .Include(item => item.StudentProfile)
                .ThenInclude(profile => profile!.User)
            .Include(item => item.Scholarship)
            .FirstOrDefaultAsync(item => item.ApplicationId == applicationId);

        if (application == null)
        {
            return new ChangeResult(ChangeOutcome.NotFound);
        }

        var previousStatus = application.Status;
        var newStatus = ApplicationStatuses.Normalize(status);
        var remarks = string.IsNullOrWhiteSpace(adminRemarks) ? null : adminRemarks.Trim();

        string? problem = null;

        if (application.Status == ApplicationStatuses.Withdrawn)
        {
            problem = "The student cancelled this application, so its status can no longer be changed.";
        }
        else if (newStatus == ApplicationStatuses.Withdrawn)
        {
            problem = "Only the student can cancel an application.";
        }
        else if (newStatus == ApplicationStatuses.Rejected && remarks == null)
        {
            problem = "Enter remarks before rejecting, so the student knows why.";
        }
        else if (remarks != null && remarks.Length > 1000)
        {
            problem = "Remarks must be 1000 characters or fewer.";
        }

        if (problem != null)
        {
            return new ChangeResult(ChangeOutcome.Rejected, application, problem);
        }

        application.Status = newStatus;
        application.AdminRemarks = remarks;

        _context.ApplicationStatusHistory.Add(new ApplicationStatusHistory
        {
            ApplicationId = applicationId,
            ChangedByUserId = adminUserId,
            Status = newStatus,
            ChangedAtUtc = DateTime.UtcNow,
            Remarks = remarks
        });

        if (application.StudentProfile != null && newStatus != previousStatus)
        {
            _notifications.ApplicationStatusChanged(
                application.StudentProfile.UserId,
                application,
                application.Scholarship?.Title ?? "your scholarship",
                newStatus,
                remarks,
                detailsUrl);
        }

        await _context.SaveChangesAsync();

        // Approved and rejected decisions are also sent by email.
        if (_mail != null && newStatus != previousStatus
            && (newStatus == ApplicationStatuses.Approved || newStatus == ApplicationStatuses.Rejected)
            && !string.IsNullOrWhiteSpace(application.StudentProfile?.User?.Email))
        {
            _ = _mail.SendAsync(new[]
            {
                DecisionEmail(application, newStatus, remarks, detailsUrl)
            });
        }

        return new ChangeResult(ChangeOutcome.Changed, application);
    }

    private static MailItem DecisionEmail(
        ScholarshipApplication application,
        string status,
        string? remarks,
        string? detailsUrl)
    {
        var approved = status == ApplicationStatuses.Approved;
        var scholarship = application.Scholarship?.Title ?? "your scholarship";
        var name = ApplicationUserExtensions.DisplayName(application.StudentProfile?.User);

        var body = EmailTemplates.Paragraph("Hi " + name + ",")
            + EmailTemplates.Paragraph(approved
                ? "Good news! Your application for " + scholarship + " was approved. Congratulations!"
                : "Your application for " + scholarship + " was not approved this time.")
            + EmailTemplates.Paragraph("Reference: " + application.ReferenceNo);

        if (!string.IsNullOrWhiteSpace(remarks))
        {
            body += EmailTemplates.Paragraph("Remarks from the Scholarship Office: " + remarks);
        }

        return new MailItem(
            application.StudentProfile!.User!.Email!,
            approved ? "Your iSKOTrack application was approved" : "Update on your iSKOTrack application",
            EmailTemplates.Card(
                approved ? "Application approved" : "Application update",
                body,
                "View application",
                detailsUrl));
    }

    public async Task<DocumentReviewResult> ReviewDocumentAsync(
        int documentId,
        string status,
        string? adminRemarks,
        string? documentsUrl)
    {
        if (!ApplicationDocumentStatuses.IsValid(status))
        {
            return new DocumentReviewResult(ChangeOutcome.Rejected, Message: "Invalid document status.");
        }

        var document = await _context.ApplicationDocuments
            .Include(item => item.Application)
            .FirstOrDefaultAsync(item => item.ApplicationDocumentId == documentId);

        if (document == null || document.Application == null)
        {
            return new DocumentReviewResult(ChangeOutcome.NotFound);
        }

        var remarks = string.IsNullOrWhiteSpace(adminRemarks) ? null : adminRemarks.Trim();

        if (remarks != null && remarks.Length > 1000)
        {
            return new DocumentReviewResult(ChangeOutcome.Rejected, document.ApplicationId,
                Message: "Remarks must be 1000 characters or fewer.");
        }

        var newStatus = ApplicationDocumentStatuses.Normalize(status);

        if (newStatus == ApplicationDocumentStatuses.Rejected && remarks == null)
        {
            return new DocumentReviewResult(ChangeOutcome.Rejected, document.ApplicationId,
                Message: "Remarks are required when rejecting a document.");
        }

        var previousStatus = document.Status;

        document.Status = newStatus;
        document.AdminRemarks = remarks;

        if (newStatus != previousStatus && newStatus != ApplicationDocumentStatuses.Pending)
        {
            var owner = await _context.Applications
                .AsNoTracking()
                .Where(item => item.ApplicationId == document.ApplicationId)
                .Select(item => new
                {
                    item.StudentProfile!.UserId,
                    ScholarshipTitle = item.Scholarship!.Title
                })
                .FirstOrDefaultAsync();

            var requirementName = await _context.ScholarshipRequirements
                .AsNoTracking()
                .Where(item => item.RequirementId == document.RequirementId)
                .Select(item => item.Name)
                .FirstOrDefaultAsync();

            if (owner != null)
            {
                _notifications.DocumentReviewed(
                    owner.UserId,
                    requirementName ?? "A document",
                    owner.ScholarshipTitle,
                    newStatus,
                    remarks,
                    documentsUrl);
            }
        }

        await _context.SaveChangesAsync();

        return new DocumentReviewResult(ChangeOutcome.Changed, document.ApplicationId, newStatus);
    }
}
