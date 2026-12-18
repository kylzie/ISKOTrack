using ISKOTrack.Data;
using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using NUnit.Framework;

namespace ISKOTrack.Tests;

// Shared setup: a fresh in-memory SQLite database for every test, with one admin and one student.
public abstract class ServiceTestBase
{
    protected const string StudentId = "student-1";
    protected const string OtherStudentId = "student-2";
    protected const string AdminId = "admin-1";
    protected static readonly DateTime Today = new(2026, 12, 17);

    private SqliteConnection connection = null!;
    protected ApplicationDbContext Db = null!;

    [SetUp]
    public async Task CreateDatabase()
    {
        connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        Db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection).Options);
        await Db.Database.EnsureCreatedAsync();

        Db.Users.AddRange(
            new ApplicationUser { Id = StudentId, UserName = "ana" },
            new ApplicationUser { Id = OtherStudentId, UserName = "ben" },
            new ApplicationUser { Id = AdminId, UserName = "admin" });
        await Db.SaveChangesAsync();
    }

    [TearDown]
    public async Task DropDatabase()
    {
        await Db.DisposeAsync();
        await connection.DisposeAsync();
    }

    protected async Task<Scholarship> AddScholarshipAsync(
        DateTime? deadline = null,
        string status = PublicationStatuses.Active,
        DateTime? opensAt = null,
        int requirements = 0)
    {
        var scholarship = new Scholarship
        {
            Title = "Academic Grant",
            Provider = "CHED",
            Description = "For students with high grades.",
            Deadline = deadline ?? Today.AddDays(30),
            OpensAtUtc = opensAt,
            PublicationStatus = status
        };

        for (var i = 1; i <= requirements; i++)
        {
            scholarship.Requirements.Add(new ScholarshipRequirement { Name = "Document " + i });
        }

        Db.Scholarships.Add(scholarship);
        await Db.SaveChangesAsync();
        return scholarship;
    }

    protected async Task<StudentProfile> AddProfileAsync(
        string userId = StudentId,
        decimal gwa = 1.50m,
        string enrollment = "Enrolled",
        string number = "2025-04611-MN-0")
    {
        var profile = new StudentProfile
        {
            UserId = userId,
            StudentNumber = number,
            Campus = "Taguig",
            College = "CCIS",
            Program = "BSIT",
            YearLevel = 2,
            Gwa = gwa,
            IncomeBracket = "Below PHP 100,000",
            EnrollmentStatus = enrollment,
            EnrolledSchoolYear = "2026-2027",
            EnrolledSemester = "1st Semester"
        };
        Db.StudentProfiles.Add(profile);
        await Db.SaveChangesAsync();
        return profile;
    }

    protected ApplicationService Applications() =>
        new(Db, new NotificationService(Db, new MemoryCache(new MemoryCacheOptions())));
}

[TestFixture]
public class ScholarshipServiceTests : ServiceTestBase
{
    private ScholarshipService Service() => new(Db);

    [Test]
    public async Task Create_SavesScholarship()
    {
        // Arrange
        var scholarship = new Scholarship
        {
            Title = "DOST Merit", Provider = "DOST", Description = "Science grant",
            Deadline = Today.AddDays(10)
        };

        // Act
        await Service().CreateAsync(scholarship);

        // Assert
        Assert.That(await Db.Scholarships.CountAsync(), Is.EqualTo(1));
        Assert.That(scholarship.ScholarshipId, Is.GreaterThan(0));
    }

    [Test]
    public async Task GetList_StudentsSeeOnlyActive_AdminsSeeAll()
    {
        await AddScholarshipAsync(status: PublicationStatuses.Active);
        await AddScholarshipAsync(status: PublicationStatuses.Draft);
        await AddScholarshipAsync(status: PublicationStatuses.Inactive);

        var studentView = await Service().GetListAsync(includeUnpublished: false);
        var adminView = await Service().GetListAsync(includeUnpublished: true);

        Assert.That(studentView, Has.Count.EqualTo(1));
        Assert.That(adminView, Has.Count.EqualTo(3));
    }

    [Test]
    public async Task GetList_IsSortedByDeadline()
    {
        await AddScholarshipAsync(deadline: Today.AddDays(20));
        await AddScholarshipAsync(deadline: Today.AddDays(5));

        var list = await Service().GetListAsync(includeUnpublished: false);

        Assert.That(list.Select(s => s.Deadline), Is.Ordered);
    }

    [Test]
    public async Task Update_ChangesEveryEditableField()
    {
        var scholarship = await AddScholarshipAsync();
        var changes = new Scholarship
        {
            Title = "New title", Provider = "New provider", Description = "New description",
            Deadline = Today.AddDays(60), AwardAmount = 5000m, OpensAtUtc = Today,
            PublicationStatus = PublicationStatuses.Inactive
        };

        var updated = await Service().UpdateAsync(scholarship.ScholarshipId, changes);

        Db.ChangeTracker.Clear();
        var saved = await Db.Scholarships.SingleAsync();
        Assert.That(updated, Is.True);
        Assert.That(saved.Title, Is.EqualTo("New title"));
        Assert.That(saved.Provider, Is.EqualTo("New provider"));
        Assert.That(saved.AwardAmount, Is.EqualTo(5000m));
        Assert.That(saved.Deadline, Is.EqualTo(Today.AddDays(60)));
        Assert.That(saved.PublicationStatus, Is.EqualTo(PublicationStatuses.Inactive));
    }

    [Test]
    public async Task Update_UnknownId_ReturnsFalse()
    {
        var updated = await Service().UpdateAsync(999, new Scholarship());

        Assert.That(updated, Is.False);
    }

    [Test]
    public async Task Delete_WithoutApplications_RemovesScholarship()
    {
        var scholarship = await AddScholarshipAsync();

        var outcome = await Service().DeleteAsync(scholarship.ScholarshipId);

        Assert.That(outcome, Is.EqualTo(DeleteOutcome.Deleted));
        Assert.That(await Db.Scholarships.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Delete_WithApplications_IsBlocked()
    {
        var scholarship = await AddScholarshipAsync();
        var profile = await AddProfileAsync();
        Db.Applications.Add(new ScholarshipApplication
        {
            ScholarshipId = scholarship.ScholarshipId, StudentProfileId = profile.StudentProfileId
        });
        await Db.SaveChangesAsync();

        var outcome = await Service().DeleteAsync(scholarship.ScholarshipId);

        Assert.That(outcome, Is.EqualTo(DeleteOutcome.HasApplications));
        Assert.That(await Db.Scholarships.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Delete_UnknownId_ReturnsNotFound()
    {
        var outcome = await Service().DeleteAsync(999);

        Assert.That(outcome, Is.EqualTo(DeleteOutcome.NotFound));
    }
}

[TestFixture]
public class ApplyTests : ServiceTestBase
{
    [Test]
    public async Task Apply_OpenScholarship_SubmitsWithHistory()
    {
        // Arrange
        var scholarship = await AddScholarshipAsync();
        await AddProfileAsync();

        // Act
        var result = await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(ApplyOutcome.Submitted));
        var saved = await Db.Applications.Include(a => a.StatusHistory).SingleAsync();
        Assert.That(saved.Status, Is.EqualTo(ApplicationStatuses.Submitted));
        Assert.That(saved.StatusHistory, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Apply_OnTheDeadlineDay_IsAllowed()   // edge case
    {
        var scholarship = await AddScholarshipAsync(deadline: Today);
        await AddProfileAsync();

        var result = await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        Assert.That(result.Outcome, Is.EqualTo(ApplyOutcome.Submitted));
    }

    [Test]
    public async Task Apply_PastDeadline_IsBlocked()
    {
        var scholarship = await AddScholarshipAsync(deadline: Today.AddDays(-1));
        await AddProfileAsync();

        var result = await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        Assert.That(result.Outcome, Is.EqualTo(ApplyOutcome.Blocked));
        Assert.That(result.Message, Does.Contain("deadline"));
        Assert.That(await Db.Applications.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Apply_BeforeOpeningDate_IsBlocked()
    {
        var scholarship = await AddScholarshipAsync(opensAt: Today.AddDays(3));
        await AddProfileAsync();

        var result = await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        Assert.That(result.Outcome, Is.EqualTo(ApplyOutcome.Blocked));
        Assert.That(result.Message, Does.StartWith("Applications open on"));
    }

    [TestCase(PublicationStatuses.Draft)]
    [TestCase(PublicationStatuses.Inactive)]
    public async Task Apply_UnpublishedScholarship_IsBlocked(string status)
    {
        var scholarship = await AddScholarshipAsync(status: status);
        await AddProfileAsync();

        var result = await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        Assert.That(result.Outcome, Is.EqualTo(ApplyOutcome.Blocked));
    }

    [Test]
    public async Task Apply_NotEnrolled_IsBlocked()
    {
        var scholarship = await AddScholarshipAsync();
        await AddProfileAsync(enrollment: "Not Enrolled");

        var result = await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        Assert.That(result.Outcome, Is.EqualTo(ApplyOutcome.Blocked));
        Assert.That(result.Message, Does.Contain("Not Enrolled"));
    }

    [Test]
    public async Task Apply_FailsStrictEligibilityRule_IsBlocked()
    {
        var scholarship = await AddScholarshipAsync();
        Db.EligibilityCriteria.Add(new EligibilityCriterion
        {
            ScholarshipId = scholarship.ScholarshipId, Field = "Gwa", Operator = "<=",
            RequiredValue = "1.75", IsStrict = true
        });
        await Db.SaveChangesAsync();
        await AddProfileAsync(gwa: 2.25m);

        var result = await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        Assert.That(result.Outcome, Is.EqualTo(ApplyOutcome.Blocked));
        Assert.That(result.Message, Does.Contain("required rule"));
    }

    [Test]
    public async Task Apply_FailsOnlyNonStrictRule_IsAllowed()
    {
        var scholarship = await AddScholarshipAsync();
        Db.EligibilityCriteria.Add(new EligibilityCriterion
        {
            ScholarshipId = scholarship.ScholarshipId, Field = "Gwa", Operator = "<=",
            RequiredValue = "1.75", IsStrict = false
        });
        await Db.SaveChangesAsync();
        await AddProfileAsync(gwa: 2.25m);

        var result = await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        Assert.That(result.Outcome, Is.EqualTo(ApplyOutcome.Submitted));
    }

    [Test]
    public async Task Apply_Twice_SecondIsBlocked()
    {
        var scholarship = await AddScholarshipAsync();
        await AddProfileAsync();
        await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        var second = await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        Assert.That(second.Outcome, Is.EqualTo(ApplyOutcome.Blocked));
        Assert.That(second.Message, Does.Contain("already applied"));
        Assert.That(await Db.Applications.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Apply_AfterCancelling_ReusesTheSameApplication()
    {
        var scholarship = await AddScholarshipAsync();
        await AddProfileAsync();
        var first = await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);
        await Applications().CancelAsync(first.Application!.ApplicationId, StudentId);

        var again = await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        Assert.That(again.Outcome, Is.EqualTo(ApplyOutcome.Submitted));
        Assert.That(await Db.Applications.CountAsync(), Is.EqualTo(1));
        Assert.That(await Db.ApplicationStatusHistory.CountAsync(), Is.EqualTo(3));
    }

    [Test]
    public async Task Apply_WithoutProfile_AsksForProfile()
    {
        var scholarship = await AddScholarshipAsync();

        var result = await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        Assert.That(result.Outcome, Is.EqualTo(ApplyOutcome.NoProfile));
    }

    [Test]
    public async Task Apply_UnknownScholarship_ReturnsNotFound()
    {
        await AddProfileAsync();

        var result = await Applications().ApplyAsync(999, StudentId, Today);

        Assert.That(result.Outcome, Is.EqualTo(ApplyOutcome.ScholarshipNotFound));
    }

    [Test]
    public async Task Apply_ScholarshipWithRequirements_SendsStudentToUploads()
    {
        var scholarship = await AddScholarshipAsync(requirements: 2);
        await AddProfileAsync();

        var result = await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        Assert.That(result.HasRequirements, Is.True);
    }
}

[TestFixture]
public class ApplicationStatusTests : ServiceTestBase
{
    private async Task<ScholarshipApplication> SubmittedApplicationAsync()
    {
        var scholarship = await AddScholarshipAsync();
        await AddProfileAsync();
        var result = await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);
        return result.Application!;
    }

    [Test]
    public async Task Cancel_PendingApplication_IsWithdrawn()
    {
        var application = await SubmittedApplicationAsync();

        var result = await Applications().CancelAsync(application.ApplicationId, StudentId);

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.Changed));
        Assert.That(result.Application!.Status, Is.EqualTo(ApplicationStatuses.Withdrawn));
    }

    [Test]
    public async Task Cancel_AnotherStudentsApplication_IsNotFound()
    {
        var application = await SubmittedApplicationAsync();

        var result = await Applications().CancelAsync(application.ApplicationId, OtherStudentId);

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.NotFound));
    }

    [Test]
    public async Task Cancel_AfterReview_IsRejected()
    {
        var application = await SubmittedApplicationAsync();
        await Applications().UpdateStatusAsync(application.ApplicationId,
            ApplicationStatuses.UnderReview, null, AdminId, null);

        var result = await Applications().CancelAsync(application.ApplicationId, StudentId);

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.Rejected));
    }

    [Test]
    public async Task UpdateStatus_Approve_SavesHistoryAndNotifiesStudent()
    {
        var application = await SubmittedApplicationAsync();

        var result = await Applications().UpdateStatusAsync(application.ApplicationId,
            "approved", "Congratulations", AdminId, "/Applications/Details/1");

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.Changed));
        Assert.That(result.Application!.Status, Is.EqualTo(ApplicationStatuses.Approved));
        Assert.That(await Db.ApplicationStatusHistory.CountAsync(), Is.EqualTo(2));
        Assert.That(await Db.Notifications.CountAsync(n => n.UserId == StudentId), Is.EqualTo(1));
    }

    [Test]
    public async Task UpdateStatus_RejectWithoutRemarks_IsRefused()
    {
        var application = await SubmittedApplicationAsync();

        var result = await Applications().UpdateStatusAsync(application.ApplicationId,
            ApplicationStatuses.Rejected, "   ", AdminId, null);

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.Rejected));
        Assert.That(result.Message, Does.Contain("remarks"));
    }

    [Test]
    public async Task UpdateStatus_AdminCannotWithdraw()
    {
        var application = await SubmittedApplicationAsync();

        var result = await Applications().UpdateStatusAsync(application.ApplicationId,
            ApplicationStatuses.Withdrawn, null, AdminId, null);

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.Rejected));
    }

    [Test]
    public async Task UpdateStatus_WithdrawnApplication_IsLocked()
    {
        var application = await SubmittedApplicationAsync();
        await Applications().CancelAsync(application.ApplicationId, StudentId);

        var result = await Applications().UpdateStatusAsync(application.ApplicationId,
            ApplicationStatuses.Approved, null, AdminId, null);

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.Rejected));
    }

    [Test]
    public async Task UpdateStatus_RemarksOver1000Characters_IsRefused()   // boundary
    {
        var application = await SubmittedApplicationAsync();

        var result = await Applications().UpdateStatusAsync(application.ApplicationId,
            ApplicationStatuses.Approved, new string('x', 1001), AdminId, null);

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.Rejected));
    }

    [Test]
    public async Task UpdateStatus_UnknownStatus_IsRefused()
    {
        var application = await SubmittedApplicationAsync();

        var result = await Applications().UpdateStatusAsync(application.ApplicationId,
            "Maybe", null, AdminId, null);

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.Rejected));
    }
}

[TestFixture]
public class DocumentTests : ServiceTestBase
{
    private async Task<ApplicationDocument> UploadedDocumentAsync()
    {
        var scholarship = await AddScholarshipAsync(requirements: 1);
        await AddProfileAsync();
        var applied = await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);
        var document = new ApplicationDocument
        {
            ApplicationId = applied.Application!.ApplicationId,
            RequirementId = scholarship.Requirements.First().RequirementId,
            OriginalFileName = "grades.pdf",
            StoredFilePath = "uploads/test.pdf",
            ContentType = "application/pdf",
            FileSizeBytes = 1000
        };
        Db.ApplicationDocuments.Add(document);
        await Db.SaveChangesAsync();
        return document;
    }

    private static IFormFile File(string name, byte[] content) =>
        new FormFile(new MemoryStream(content), 0, content.Length, "file", name);

    private static readonly byte[] PdfHeader = { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37 };
    private static readonly byte[] PngHeader = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    [Test]
    public async Task Upload_RealPdf_IsAccepted()
    {
        var error = await UploadRules.ValidateAsync(File("grades.pdf", PdfHeader), new ScholarshipRequirement());

        Assert.That(error, Is.Null);
    }

    [Test]
    public async Task Upload_RealPng_IsAccepted()
    {
        var error = await UploadRules.ValidateAsync(File("id.png", PngHeader), new ScholarshipRequirement());

        Assert.That(error, Is.Null);
    }

    [Test]
    public async Task Upload_RenamedFile_IsRejected()   // a .txt renamed to .pdf
    {
        var error = await UploadRules.ValidateAsync(
            File("grades.pdf", "hello world"u8.ToArray()), new ScholarshipRequirement());

        Assert.That(error, Does.Contain("does not look like a real PDF"));
    }

    [TestCase("virus.exe")]
    [TestCase("notes.docx")]
    [TestCase("noextension")]
    public async Task Upload_WrongType_IsRejected(string name)
    {
        var error = await UploadRules.ValidateAsync(File(name, PdfHeader), new ScholarshipRequirement());

        Assert.That(error, Does.StartWith("Only"));
    }

    [Test]
    public async Task Upload_PngWhenRequirementAllowsPdfOnly_IsRejected()
    {
        var pdfOnly = new ScholarshipRequirement { AllowedFileTypes = "pdf" };

        var error = await UploadRules.ValidateAsync(File("id.png", PngHeader), pdfOnly);

        Assert.That(error, Is.EqualTo("Only PDF files are accepted."));
    }

    [Test]
    public async Task Upload_OverRequirementSizeLimit_IsRejected()   // boundary
    {
        var oneMb = new ScholarshipRequirement { MaxFileSizeBytes = 1024 * 1024 };
        var content = new byte[1024 * 1024 + 1];
        PdfHeader.CopyTo(content, 0);

        var error = await UploadRules.ValidateAsync(File("big.pdf", content), oneMb);

        Assert.That(error, Does.Contain("1 MB or smaller"));
    }

    [Test]
    public async Task Upload_EmptyFile_IsRejected()
    {
        var error = await UploadRules.ValidateAsync(File("empty.pdf", Array.Empty<byte>()), new ScholarshipRequirement());

        Assert.That(error, Is.EqualTo("Please select a document."));
    }

    [Test]
    public void SizeLimit_NeverExceeds5Mb()
    {
        var huge = new ScholarshipRequirement { MaxFileSizeBytes = 50 * 1024 * 1024 };

        Assert.That(UploadRules.MaxFor(huge), Is.EqualTo(UploadRules.MaxBytes));
    }

    [Test]
    public async Task Review_Approve_NotifiesStudent()
    {
        var document = await UploadedDocumentAsync();

        var result = await Applications().ReviewDocumentAsync(
            document.ApplicationDocumentId, "Approved", null, "/docs");

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.Changed));
        Db.ChangeTracker.Clear();
        Assert.That((await Db.ApplicationDocuments.SingleAsync()).Status,
            Is.EqualTo(ApplicationDocumentStatuses.Approved));
        Assert.That(await Db.Notifications.CountAsync(n => n.UserId == StudentId), Is.EqualTo(1));
    }

    [Test]
    public async Task Review_RejectWithoutRemarks_IsRefused()
    {
        var document = await UploadedDocumentAsync();

        var result = await Applications().ReviewDocumentAsync(
            document.ApplicationDocumentId, "Rejected", "", null);

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.Rejected));
        Db.ChangeTracker.Clear();
        Assert.That((await Db.ApplicationDocuments.SingleAsync()).Status,
            Is.EqualTo(ApplicationDocumentStatuses.Pending));
    }

    [Test]
    public async Task Review_RejectWithRemarks_SavesRemarks()
    {
        var document = await UploadedDocumentAsync();

        await Applications().ReviewDocumentAsync(
            document.ApplicationDocumentId, "Rejected", "  Blurry scan  ", null);

        Db.ChangeTracker.Clear();
        var saved = await Db.ApplicationDocuments.SingleAsync();
        Assert.That(saved.Status, Is.EqualTo(ApplicationDocumentStatuses.Rejected));
        Assert.That(saved.AdminRemarks, Is.EqualTo("Blurry scan"));
    }

    [Test]
    public async Task Review_UnknownDocument_IsNotFound()
    {
        var result = await Applications().ReviewDocumentAsync(999, "Approved", null, null);

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.NotFound));
    }
}

[TestFixture]
public class EligibilityMatcherTests
{
    private static StudentProfile Student(decimal gwa = 1.50m, int year = 2,
        string college = "CCIS", string income = "Low") => new()
    {
        Gwa = gwa, YearLevel = year, College = college, IncomeBracket = income
    };

    private static EligibilityCriterion Rule(string field, string op,
        string value, bool strict = true) => new()
    {
        Field = field, Operator = op, RequiredValue = value, IsStrict = strict
    };

    [Test]
    public void AllRulesMet_IsEligible()
    {
        var result = EligibilityMatcher.Evaluate(Student(gwa: 1.50m, year: 2),
            new[] { Rule("Gwa", "<=", "1.75"), Rule("YearLevel", ">=", "2") });

        Assert.That(result.Level, Is.EqualTo(MatchLevel.Eligible));
        Assert.That(result.Checks, Has.All.Matches<CriterionCheck>(c => c.Passed));
    }

    [Test]
    public void StrictRuleFails_IsNotEligible()
    {
        var result = EligibilityMatcher.Evaluate(Student(gwa: 2.25m),
            new[] { Rule("Gwa", "<=", "1.75", strict: true) });

        Assert.That(result.Level, Is.EqualTo(MatchLevel.NotEligible));
    }

    [Test]
    public void OnlyNonStrictRuleFails_IsPartial()
    {
        var result = EligibilityMatcher.Evaluate(Student(income: "High"),
            new[] { Rule("IncomeBracket", "=", "Low", strict: false) });

        Assert.That(result.Level, Is.EqualTo(MatchLevel.Partial));
    }

    [TestCase(1.75, true)]    // exactly on the limit
    [TestCase(1.76, false)]   // just over
    public void GwaLimit_IsInclusive(decimal gwa, bool eligible)
    {
        var result = EligibilityMatcher.Evaluate(Student(gwa: gwa),
            new[] { Rule("Gwa", "<=", "1.75") });

        Assert.That(result.Level == MatchLevel.Eligible, Is.EqualTo(eligible));
    }

    [Test]
    public void College_IgnoresCaseAndSpaces()
    {
        var result = EligibilityMatcher.Evaluate(Student(college: "  ccis "),
            new[] { Rule("College", "=", "CCIS") });

        Assert.That(result.Level, Is.EqualTo(MatchLevel.Eligible));
    }

    [Test]
    public void NonNumericRuleValue_FailsSafely()
    {
        var result = EligibilityMatcher.Evaluate(Student(),
            new[] { Rule("Gwa", "<=", "abc") });

        Assert.That(result.Level, Is.EqualTo(MatchLevel.NotEligible));
    }

    [Test]
    public void NoRules_IsEligible()
    {
        var result = EligibilityMatcher.Evaluate(Student(), Array.Empty<EligibilityCriterion>());

        Assert.That(result.Level, Is.EqualTo(MatchLevel.Eligible));
        Assert.That(result.Checks, Is.Empty);
    }
}

[TestFixture]
public class ApplicationListTests : ServiceTestBase
{
    private async Task<(ScholarshipApplication Mine, ScholarshipApplication Theirs)> TwoApplicationsAsync()
    {
        var scholarship = await AddScholarshipAsync();
        await AddProfileAsync();
        await AddProfileAsync(OtherStudentId, number: "2025-00001-MN-0");
        var mine = await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);
        var theirs = await Applications().ApplyAsync(scholarship.ScholarshipId, OtherStudentId, Today);
        return (mine.Application!, theirs.Application!);
    }

    [Test]
    public async Task List_Student_SeesOnlyOwnApplications()
    {
        var (mine, _) = await TwoApplicationsAsync();

        var list = await Applications().GetListAsync(StudentId);

        Assert.That(list.Select(item => item.ApplicationId), Is.EqualTo(new[] { mine.ApplicationId }));
    }

    [Test]
    public async Task List_Admin_SeesEveryApplication()
    {
        await TwoApplicationsAsync();

        var list = await Applications().GetListAsync(null);

        Assert.That(list, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Details_OwnApplication_IncludesRequirementsAndDocuments()
    {
        var (mine, _) = await TwoApplicationsAsync();

        var details = await Applications().GetDetailsAsync(mine.ApplicationId, StudentId);

        Assert.That(details, Is.Not.Null);
        Assert.That(details!.Application.Scholarship, Is.Not.Null);
        Assert.That(details.Documents, Is.Empty);
    }

    [Test]
    public async Task Details_AnotherStudentsApplication_IsHidden()
    {
        var (_, theirs) = await TwoApplicationsAsync();

        var details = await Applications().GetDetailsAsync(theirs.ApplicationId, StudentId);

        Assert.That(details, Is.Null);
    }

    [Test]
    public async Task Details_Admin_CanOpenAnyApplication()
    {
        var (_, theirs) = await TwoApplicationsAsync();

        var details = await Applications().GetDetailsAsync(theirs.ApplicationId, null);

        Assert.That(details, Is.Not.Null);
    }
}

[TestFixture]
public class StudentProfileServiceTests : ServiceTestBase
{
    private StudentProfileService Service() => new(Db);

    private static StudentProfile NewProfile(string number = "2025-04611-MN-0") => new()
    {
        StudentNumber = number,
        Campus = "Taguig",
        College = "CCIS",
        Program = "BSIT",
        YearLevel = 2,
        Gwa = 1.75m,
        IncomeBracket = "Below PHP 100,000",
        EnrollmentStatus = "Enrolled",
        EnrolledSchoolYear = "2026-2027",
        EnrolledSemester = "1st Semester"
    };

    [Test]
    public async Task Create_SavesProfileWithMemberId()
    {
        var profile = NewProfile();

        await Service().CreateAsync(profile, StudentId);

        var saved = await Db.StudentProfiles.SingleAsync();
        Assert.That(saved.UserId, Is.EqualTo(StudentId));
        Assert.That(saved.MemberId, Does.StartWith("STU-").And.EndWith(profile.StudentProfileId.ToString("D6")));
    }

    [Test]
    public async Task Create_ReservesStudentNumberOnAccount()
    {
        await Service().CreateAsync(NewProfile(), StudentId);

        Assert.That(await Service().GetRegisteredNumberAsync(StudentId), Is.EqualTo("2025-04611-MN-0"));
    }

    [Test]
    public async Task NumberTaken_ByAnotherProfile_IsTrue()
    {
        await AddProfileAsync(OtherStudentId, number: "2025-00001-MN-0");

        Assert.That(await Service().IsNumberTakenAsync("2025-00001-MN-0", StudentId), Is.True);
    }

    [Test]
    public async Task NumberTaken_ReservedByAnotherAccount_IsTrue()
    {
        var other = await Db.Users.SingleAsync(user => user.Id == OtherStudentId);
        other.RegisteredStudentNumber = "2025-00001-MN-0";
        await Db.SaveChangesAsync();

        Assert.That(await Service().IsNumberTakenAsync("2025-00001-MN-0", StudentId), Is.True);
    }

    [Test]
    public async Task NumberTaken_OwnProfileWhenEditing_IsFalse()
    {
        var profile = await AddProfileAsync();

        var taken = await Service().IsNumberTakenAsync(profile.StudentNumber, StudentId, profile.StudentProfileId);

        Assert.That(taken, Is.False);
    }

    [Test]
    public async Task Update_OwnProfile_SavesChanges()
    {
        var profile = await AddProfileAsync();
        var values = NewProfile(profile.StudentNumber);
        values.Gwa = 1.25m;
        values.YearLevel = 3;

        var updated = await Service().UpdateAsync(profile.StudentProfileId, StudentId, values);

        Assert.That(updated, Is.True);
        var saved = await Db.StudentProfiles.AsNoTracking().SingleAsync();
        Assert.That(saved.Gwa, Is.EqualTo(1.25m));
        Assert.That(saved.YearLevel, Is.EqualTo(3));
    }

    [Test]
    public async Task Update_AnotherStudentsProfile_IsRefused()
    {
        var profile = await AddProfileAsync(OtherStudentId);

        var updated = await Service().UpdateAsync(profile.StudentProfileId, StudentId, NewProfile());

        Assert.That(updated, Is.False);
    }

    [Test]
    public async Task FindOwned_AnotherStudentsProfile_IsNull()
    {
        var profile = await AddProfileAsync(OtherStudentId);

        Assert.That(await Service().FindOwnedAsync(profile.StudentProfileId, StudentId), Is.Null);
    }

    [Test]
    public async Task Delete_ProfileWithoutApplications_IsRemoved()
    {
        var profile = await AddProfileAsync();

        var outcome = await Service().DeleteAsync(profile.StudentProfileId, StudentId);

        Assert.That(outcome, Is.EqualTo(DeleteOutcome.Deleted));
        Assert.That(await Db.StudentProfiles.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Delete_ProfileWithApplications_IsBlocked()
    {
        var scholarship = await AddScholarshipAsync();
        var profile = await AddProfileAsync();
        await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        var outcome = await Service().DeleteAsync(profile.StudentProfileId, StudentId);

        Assert.That(outcome, Is.EqualTo(DeleteOutcome.HasApplications));
        Assert.That(await Db.StudentProfiles.CountAsync(), Is.EqualTo(1));
    }
}

[TestFixture]
public class DocumentServiceTests : ServiceTestBase
{
    private string webRoot = null!;

    [SetUp]
    public void CreateUploadFolder()
    {
        webRoot = Path.Combine(Path.GetTempPath(), "iskotrack-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(webRoot);
    }

    [TearDown]
    public void DeleteUploadFolder()
    {
        if (Directory.Exists(webRoot))
        {
            Directory.Delete(webRoot, recursive: true);
        }
    }

    private LocalFileStore Files() => new(webRoot);

    private DocumentService Service() => new(Db, Files());

    private static readonly byte[] Pdf = { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37 };

    private static IFormFile PdfFile(string name = "grades.pdf") =>
        new FormFile(new MemoryStream(Pdf), 0, Pdf.Length, "file", name);

    private async Task<(ScholarshipApplication Application, int RequirementId)> ApplicationWithRequirementAsync()
    {
        var scholarship = await AddScholarshipAsync(requirements: 1);
        await AddProfileAsync();
        var applied = await Applications().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);
        var application = (await Service().GetApplicationAsync(applied.Application!.ApplicationId))!;
        return (application, scholarship.Requirements.First().RequirementId);
    }

    [Test]
    public async Task Upload_ValidPdf_SavesFileAndRecord()
    {
        var (application, requirementId) = await ApplicationWithRequirementAsync();

        var result = await Service().UploadAsync(application, requirementId, PdfFile());

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.Changed));
        var document = await Db.ApplicationDocuments.SingleAsync();
        Assert.That(document.Status, Is.EqualTo(ApplicationDocumentStatuses.Pending));
        Assert.That(document.OriginalFileName, Is.EqualTo("grades.pdf"));
        Assert.That(System.IO.File.Exists(Files().GetPhysicalPath(document.StoredFilePath)), Is.True);
    }

    [Test]
    public async Task Upload_Again_ReplacesOldFile()
    {
        var (application, requirementId) = await ApplicationWithRequirementAsync();
        await Service().UploadAsync(application, requirementId, PdfFile("first.pdf"));
        var firstPath = Files().GetPhysicalPath((await Db.ApplicationDocuments.AsNoTracking().SingleAsync()).StoredFilePath);

        await Service().UploadAsync(application, requirementId, PdfFile("second.pdf"));

        var document = await Db.ApplicationDocuments.AsNoTracking().SingleAsync();
        Assert.That(document.OriginalFileName, Is.EqualTo("second.pdf"));
        Assert.That(System.IO.File.Exists(firstPath), Is.False);
    }

    [Test]
    public async Task Upload_RequirementFromAnotherScholarship_IsNotFound()
    {
        var (application, _) = await ApplicationWithRequirementAsync();
        var other = await AddScholarshipAsync(requirements: 1);

        var result = await Service().UploadAsync(application, other.Requirements.First().RequirementId, PdfFile());

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.NotFound));
    }

    [Test]
    public async Task Upload_AfterApplicationReviewed_IsRejected()
    {
        var (application, requirementId) = await ApplicationWithRequirementAsync();
        await Applications().UpdateStatusAsync(
            application.ApplicationId, ApplicationStatuses.UnderReview, null, AdminId, null);
        var reloaded = (await Service().GetApplicationAsync(application.ApplicationId))!;

        var result = await Service().UploadAsync(reloaded, requirementId, PdfFile());

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.Rejected));
        Assert.That(result.Message, Does.Contain("Pending"));
    }

    [Test]
    public async Task Upload_FakePdf_IsRejectedAndNothingSaved()
    {
        var (application, requirementId) = await ApplicationWithRequirementAsync();
        var fake = new FormFile(new MemoryStream("not a pdf"u8.ToArray()), 0, 9, "file", "grades.pdf");

        var result = await Service().UploadAsync(application, requirementId, fake);

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.Rejected));
        Assert.That(await Db.ApplicationDocuments.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Upload_ApprovedDocument_CannotBeReplaced()
    {
        var (application, requirementId) = await ApplicationWithRequirementAsync();
        await Service().UploadAsync(application, requirementId, PdfFile());
        var document = await Db.ApplicationDocuments.SingleAsync();
        document.Status = ApplicationDocumentStatuses.Approved;
        await Db.SaveChangesAsync();

        var result = await Service().UploadAsync(application, requirementId, PdfFile("new.pdf"));

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.Rejected));
        Assert.That(result.Message, Does.Contain("can no longer be replaced"));
    }

    [Test]
    public async Task Delete_PendingDocument_RemovesRecordAndFile()
    {
        var (application, requirementId) = await ApplicationWithRequirementAsync();
        await Service().UploadAsync(application, requirementId, PdfFile());
        var document = (await Service().GetDocumentAsync((await Db.ApplicationDocuments.SingleAsync()).ApplicationDocumentId))!;
        var path = Files().GetPhysicalPath(document.StoredFilePath);

        var result = await Service().DeleteAsync(document);

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.Changed));
        Assert.That(await Db.ApplicationDocuments.CountAsync(), Is.Zero);
        Assert.That(System.IO.File.Exists(path), Is.False);
    }

    [Test]
    public async Task Delete_ApprovedDocument_IsRejected()
    {
        var (application, requirementId) = await ApplicationWithRequirementAsync();
        await Service().UploadAsync(application, requirementId, PdfFile());
        var document = (await Service().GetDocumentAsync((await Db.ApplicationDocuments.SingleAsync()).ApplicationDocumentId))!;
        document.Status = ApplicationDocumentStatuses.Approved;
        await Db.SaveChangesAsync();

        var result = await Service().DeleteAsync(document);

        Assert.That(result.Outcome, Is.EqualTo(ChangeOutcome.Rejected));
        Assert.That(await Db.ApplicationDocuments.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public void FileStore_PathOutsideUploadFolder_IsRefused()
    {
        Assert.That(Files().GetPhysicalPath("/../../secret.txt"), Is.Null);
    }
}

public class PostImageTests : ServiceTestBase
{
    private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 };

    private static FormFile File(byte[] bytes, string name = "poster.png") =>
        new(new MemoryStream(bytes), 0, bytes.Length, "image", name);

    private ScholarshipService Service() => new(Db);

    private static Scholarship NewScholarship() => new()
    {
        Title = "Poster Grant", Provider = "PUP", Description = "With a poster",
        Deadline = Today.AddDays(10)
    };

    [Test]
    public async Task Upload_AcceptsPngJpgAndWebp()
    {
        var jpg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0 };
        var webp = new byte[] { 0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x57, 0x45, 0x42, 0x50 };

        Assert.That((await ImageUpload.ReadAsync(File(Png))).Image!.ContentType, Is.EqualTo("image/png"));
        Assert.That((await ImageUpload.ReadAsync(File(jpg))).Image!.ContentType, Is.EqualTo("image/jpeg"));
        Assert.That((await ImageUpload.ReadAsync(File(webp))).Image!.ContentType, Is.EqualTo("image/webp"));
    }

    [Test]
    public async Task Upload_RejectsNonImageEvenWithImageName()
    {
        var result = await ImageUpload.ReadAsync(File(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }, "fake.png"));

        Assert.That(result.Image, Is.Null);
        Assert.That(result.Error, Does.Contain("PNG, JPG or WebP"));
    }

    [Test]
    public async Task Upload_RejectsFilesOver2Mb()
    {
        var big = new byte[ImageUpload.MaxBytes + 1];
        Png.CopyTo(big, 0);

        var result = await ImageUpload.ReadAsync(File(big));

        Assert.That(result.Image, Is.Null);
        Assert.That(result.Error, Does.Contain("2 MB"));
    }

    [Test]
    public async Task Upload_NoFileIsNotAnError()
    {
        var result = await ImageUpload.ReadAsync(null);

        Assert.That(result.Image, Is.Null);
        Assert.That(result.Error, Is.Null);
    }

    [Test]
    public async Task Create_WithImage_StoresAndReturnsIt()
    {
        var scholarship = NewScholarship();

        await Service().CreateAsync(scholarship, new NewImage(Png, "image/png"));

        var image = await Service().GetImageAsync(scholarship.ScholarshipId);
        Assert.That(image, Is.Not.Null);
        Assert.That(image!.ContentType, Is.EqualTo("image/png"));
        Assert.That(image.Data, Is.EqualTo(Png));
    }

    [Test]
    public async Task Update_NewImageReplacesTheOldOne()
    {
        var scholarship = NewScholarship();
        await Service().CreateAsync(scholarship, new NewImage(Png, "image/png"));
        var jpg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 };

        await Service().UpdateAsync(scholarship.ScholarshipId, NewScholarship(), new NewImage(jpg, "image/jpeg"));

        Assert.That(await Db.StoredImages.CountAsync(), Is.EqualTo(1));
        Assert.That((await Service().GetImageAsync(scholarship.ScholarshipId))!.ContentType, Is.EqualTo("image/jpeg"));
    }

    [Test]
    public async Task Update_WithoutImageKeepsTheCurrentOne()
    {
        var scholarship = NewScholarship();
        await Service().CreateAsync(scholarship, new NewImage(Png, "image/png"));

        await Service().UpdateAsync(scholarship.ScholarshipId, NewScholarship());

        Assert.That(await Service().GetImageAsync(scholarship.ScholarshipId), Is.Not.Null);
    }

    [Test]
    public async Task Update_RemoveImageDeletesIt()
    {
        var scholarship = NewScholarship();
        await Service().CreateAsync(scholarship, new NewImage(Png, "image/png"));

        await Service().UpdateAsync(scholarship.ScholarshipId, NewScholarship(), removeImage: true);

        Assert.That(await Service().GetImageAsync(scholarship.ScholarshipId), Is.Null);
        Assert.That(await Db.StoredImages.CountAsync(), Is.EqualTo(0));
    }

    [Test]
    public async Task Delete_AlsoDeletesTheImage()
    {
        var scholarship = NewScholarship();
        await Service().CreateAsync(scholarship, new NewImage(Png, "image/png"));

        await Service().DeleteAsync(scholarship.ScholarshipId);

        Assert.That(await Db.StoredImages.CountAsync(), Is.EqualTo(0));
    }
}
