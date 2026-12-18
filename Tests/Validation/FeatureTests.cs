using System.IO.Compression;
using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace ISKOTrack.Tests;

public class FakeMail : IMailNotifier
{
    public List<MailItem> Sent { get; } = new();

    public Task SendAsync(IEnumerable<MailItem> items)
    {
        Sent.AddRange(items);
        return Task.CompletedTask;
    }
}

// Shared setup for the notification, filter, export and dashboard tests.
public abstract class FeatureTestBase : ServiceTestBase
{
    protected FakeMail Mail = null!;

    [SetUp]
    public async Task SetUpFeatures()
    {
        Mail = new FakeMail();

        foreach (var user in Db.Users)
        {
            user.Email = user.UserName + "@example.org";
            user.FirstName = user.UserName;
            user.LastName = "Test";
        }

        Db.Roles.Add(new IdentityRole { Id = "role-student", Name = "Student", NormalizedName = "STUDENT" });
        Db.UserRoles.Add(new IdentityUserRole<string> { RoleId = "role-student", UserId = StudentId });
        Db.UserRoles.Add(new IdentityUserRole<string> { RoleId = "role-student", UserId = OtherStudentId });
        await Db.SaveChangesAsync();
    }

    protected NotificationService Notifications() => new(Db, new MemoryCache(new MemoryCacheOptions()));

    protected ApplicationService ApplicationsWithMail() => new(Db, Notifications(), Mail);

    protected ScholarshipAlertService Alerts() => new(Db, Notifications(), Mail);

    protected async Task AddRuleAsync(Scholarship scholarship, string field, string op, string value, bool strict = true)
    {
        Db.EligibilityCriteria.Add(new EligibilityCriterion
        {
            ScholarshipId = scholarship.ScholarshipId,
            Field = field,
            Operator = op,
            RequiredValue = value,
            IsStrict = strict
        });
        await Db.SaveChangesAsync();
    }

    protected Task<int> NotificationCountAsync(string userId, string kind) =>
        Db.Notifications.CountAsync(item => item.UserId == userId && item.Kind == kind);
}

public class DecisionEmailTests : FeatureTestBase
{
    private async Task<ScholarshipApplication> SubmittedAsync()
    {
        var scholarship = await AddScholarshipAsync();
        await AddProfileAsync();
        return (await ApplicationsWithMail().ApplyAsync(scholarship.ScholarshipId, StudentId, Today)).Application!;
    }

    [Test]
    public async Task Approving_SendsAnEmailAndAnInAppAlert()
    {
        var application = await SubmittedAsync();

        await ApplicationsWithMail().UpdateStatusAsync(application.ApplicationId,
            ApplicationStatuses.Approved, "Congratulations", AdminId, "https://site/Applications/Details/1");

        Assert.That(Mail.Sent, Has.Count.EqualTo(1));
        Assert.That(Mail.Sent[0].To, Is.EqualTo("ana@example.org"));
        Assert.That(Mail.Sent[0].Subject, Does.Contain("approved"));
        Assert.That(Mail.Sent[0].Html, Does.Contain("https://site/Applications/Details/1"));
        Assert.That(await NotificationCountAsync(StudentId, NotificationKinds.Application), Is.EqualTo(1));
    }

    [Test]
    public async Task Rejecting_SendsAnEmailWithTheRemarks()
    {
        var application = await SubmittedAsync();

        await ApplicationsWithMail().UpdateStatusAsync(application.ApplicationId,
            ApplicationStatuses.Rejected, "GWA is too high", AdminId, null);

        Assert.That(Mail.Sent, Has.Count.EqualTo(1));
        Assert.That(Mail.Sent[0].Html, Does.Contain("not approved"));
        Assert.That(Mail.Sent[0].Html, Does.Contain("GWA is too high"));
    }

    [Test]
    public async Task UnderReview_SendsNoEmail()
    {
        var application = await SubmittedAsync();

        await ApplicationsWithMail().UpdateStatusAsync(application.ApplicationId,
            ApplicationStatuses.UnderReview, null, AdminId, null);

        Assert.That(Mail.Sent, Is.Empty);
    }

    [Test]
    public async Task SameStatusAgain_DoesNotEmailTwice()
    {
        var application = await SubmittedAsync();
        var service = ApplicationsWithMail();

        await service.UpdateStatusAsync(application.ApplicationId, ApplicationStatuses.Approved, null, AdminId, null);
        await service.UpdateStatusAsync(application.ApplicationId, ApplicationStatuses.Approved, null, AdminId, null);

        Assert.That(Mail.Sent, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task StudentWithoutEmail_IsStillDecidedInTheApp()
    {
        var application = await SubmittedAsync();
        Db.Users.Single(user => user.Id == StudentId).Email = null;
        await Db.SaveChangesAsync();

        await ApplicationsWithMail().UpdateStatusAsync(application.ApplicationId,
            ApplicationStatuses.Approved, null, AdminId, null);

        Assert.That(Mail.Sent, Is.Empty);
        Assert.That(await NotificationCountAsync(StudentId, NotificationKinds.Application), Is.EqualTo(1));
    }

    [Test]
    public async Task MailNotifier_SwallowsDeliveryFailures()
    {
        var notifier = new MailNotifier(new FailingSender(), NullLogger<MailNotifier>.Instance);

        Assert.DoesNotThrowAsync(() => notifier.SendAsync(new[] { new MailItem("a@b.c", "s", "h") }));
        await Task.CompletedTask;
    }

    private sealed class FailingSender : IEmailSender
    {
        public Task SendEmailAsync(string email, string subject, string htmlMessage) =>
            throw new InvalidOperationException("SMTP is down");
    }
}

public class MatchingAlertTests : FeatureTestBase
{
    [Test]
    public async Task MatchingStudent_IsAlertedInTheAppAndByEmail()
    {
        await AddProfileAsync(StudentId, gwa: 1.50m);
        var scholarship = await AddScholarshipAsync();
        await AddRuleAsync(scholarship, "Gwa", "<=", "2.00");

        var count = await Alerts().NotifyMatchingStudentsAsync(scholarship.ScholarshipId, "https://site");

        Assert.That(count, Is.EqualTo(1));
        Assert.That(await NotificationCountAsync(StudentId, NotificationKinds.Match), Is.EqualTo(1));
        Assert.That(Mail.Sent, Has.Count.EqualTo(1));
        Assert.That(Mail.Sent[0].Html, Does.Contain("https://site/Scholarships/Details/" + scholarship.ScholarshipId));
    }

    [Test]
    public async Task StudentWhoDoesNotMeetAStrictRule_IsNotAlerted()
    {
        await AddProfileAsync(StudentId, gwa: 2.80m);
        var scholarship = await AddScholarshipAsync();
        await AddRuleAsync(scholarship, "Gwa", "<=", "2.00");

        var count = await Alerts().NotifyMatchingStudentsAsync(scholarship.ScholarshipId, null);

        Assert.That(count, Is.EqualTo(0));
        Assert.That(Mail.Sent, Is.Empty);
    }

    [Test]
    public async Task EachStudentIsAlertedOnlyOnce()
    {
        await AddProfileAsync(StudentId);
        var scholarship = await AddScholarshipAsync();

        await Alerts().NotifyMatchingStudentsAsync(scholarship.ScholarshipId, null);
        var second = await Alerts().NotifyMatchingStudentsAsync(scholarship.ScholarshipId, null);

        Assert.That(second, Is.EqualTo(0));
        Assert.That(await NotificationCountAsync(StudentId, NotificationKinds.Match), Is.EqualTo(1));
    }

    [Test]
    public async Task DraftScholarship_AlertsNobody()
    {
        await AddProfileAsync(StudentId);
        var scholarship = await AddScholarshipAsync(status: PublicationStatuses.Draft);

        Assert.That(await Alerts().NotifyMatchingStudentsAsync(scholarship.ScholarshipId, null), Is.EqualTo(0));
    }

    [Test]
    public async Task StudentWhoAlreadyApplied_IsNotAlerted()
    {
        await AddProfileAsync(StudentId);
        var scholarship = await AddScholarshipAsync();
        await ApplicationsWithMail().ApplyAsync(scholarship.ScholarshipId, StudentId, DateTime.Today);

        Assert.That(await Alerts().NotifyMatchingStudentsAsync(scholarship.ScholarshipId, null), Is.EqualTo(0));
    }
}

public class DeadlineReminderTests : FeatureTestBase
{
    private static DateTime Now => DateTime.Today;

    [Test]
    public async Task SavedScholarshipClosingSoon_RemindsTheStudent()
    {
        await AddProfileAsync(StudentId, gwa: 3.00m);
        var scholarship = await AddScholarshipAsync(deadline: Now.AddDays(2));
        await AddRuleAsync(scholarship, "Gwa", "<=", "1.50");
        Db.SavedScholarships.Add(new SavedScholarship { UserId = StudentId, ScholarshipId = scholarship.ScholarshipId, SavedAtUtc = DateTime.UtcNow });
        await Db.SaveChangesAsync();

        var count = await Alerts().SendDeadlineRemindersAsync(Now, 3, "https://site");

        Assert.That(count, Is.EqualTo(1));
        Assert.That(Mail.Sent, Has.Count.EqualTo(1));
        Assert.That(Mail.Sent[0].Subject, Does.Contain("Closing soon"));
        Assert.That(await NotificationCountAsync(StudentId, NotificationKinds.Deadline), Is.EqualTo(1));
    }

    [Test]
    public async Task MatchingStudentWhoDidNotSave_IsRemindedToo()
    {
        await AddProfileAsync(StudentId);
        await AddScholarshipAsync(deadline: Now.AddDays(1));

        Assert.That(await Alerts().SendDeadlineRemindersAsync(Now, 3, null), Is.EqualTo(1));
    }

    [Test]
    public async Task DeadlineFarAway_SendsNothing()
    {
        await AddProfileAsync(StudentId);
        await AddScholarshipAsync(deadline: Now.AddDays(20));

        Assert.That(await Alerts().SendDeadlineRemindersAsync(Now, 3, null), Is.EqualTo(0));
        Assert.That(Mail.Sent, Is.Empty);
    }

    [Test]
    public async Task StudentWhoApplied_IsNotReminded()
    {
        await AddProfileAsync(StudentId);
        var scholarship = await AddScholarshipAsync(deadline: Now.AddDays(2));
        await ApplicationsWithMail().ApplyAsync(scholarship.ScholarshipId, StudentId, Now);

        Assert.That(await Alerts().SendDeadlineRemindersAsync(Now, 3, null), Is.EqualTo(0));
    }

    [Test]
    public async Task ARunTwiceTheSameDay_RemindsOnlyOnce()
    {
        await AddProfileAsync(StudentId);
        await AddScholarshipAsync(deadline: Now.AddDays(2));

        await Alerts().SendDeadlineRemindersAsync(Now, 3, null);
        var second = await Alerts().SendDeadlineRemindersAsync(Now, 3, null);

        Assert.That(second, Is.EqualTo(0));
        Assert.That(Mail.Sent, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task ClosedScholarship_IsNeverRemindedAbout()
    {
        await AddProfileAsync(StudentId);
        await AddScholarshipAsync(deadline: Now.AddDays(-1));

        Assert.That(await Alerts().SendDeadlineRemindersAsync(Now, 3, null), Is.EqualTo(0));
    }
}

public class ScholarshipFilterTests : FeatureTestBase
{
    private ScholarshipService Service() => new(Db);

    private async Task<Scholarship> AddAsync(string title, decimal? amount, int daysLeft)
    {
        var scholarship = new Scholarship
        {
            Title = title, Provider = "PUP", Description = "x", AwardAmount = amount,
            Deadline = Today.AddDays(daysLeft)
        };
        Db.Scholarships.Add(scholarship);
        await Db.SaveChangesAsync();
        return scholarship;
    }

    private async Task<List<string>> TitlesAsync(ScholarshipFilter filter) =>
        (await Service().GetListAsync(true, filter, Today)).Select(item => item.Title).ToList();

    [Test]
    public async Task College_KeepsOpenToAllAndMatchingOnes()
    {
        var open = await AddAsync("Open to all", 5000, 10);
        var ccis = await AddAsync("CCIS only", 5000, 11);
        var ce = await AddAsync("CE only", 5000, 12);
        await AddRuleAsync(ccis, "College", "=", "CCIS");
        await AddRuleAsync(ce, "College", "=", "CE");

        var titles = await TitlesAsync(new ScholarshipFilter(College: "CCIS"));

        Assert.That(titles, Is.EqualTo(new[] { "Open to all", "CCIS only" }));
        Assert.That(open.ScholarshipId, Is.GreaterThan(0));
    }

    [Test]
    public async Task MinAmount_HidesSmallerAwards()
    {
        await AddAsync("Small", 3000, 10);
        await AddAsync("Big", 20000, 10);
        await AddAsync("No amount", null, 10);

        Assert.That(await TitlesAsync(new ScholarshipFilter(MinAmount: 10000)), Is.EqualTo(new[] { "Big" }));
    }

    [Test]
    public async Task ClosingWithin_KeepsOnlyUpcomingDeadlines()
    {
        await AddAsync("Soon", 1, 5);
        await AddAsync("Later", 1, 40);
        await AddAsync("Past", 1, -3);

        Assert.That(await TitlesAsync(new ScholarshipFilter(ClosingWithinDays: 7)), Is.EqualTo(new[] { "Soon" }));
    }

    [Test]
    public async Task OpenOnly_HidesClosedScholarships()
    {
        await AddAsync("Open", 1, 5);
        await AddAsync("Closed", 1, -3);

        Assert.That(await TitlesAsync(new ScholarshipFilter(OpenOnly: true)), Is.EqualTo(new[] { "Open" }));
    }

    [Test]
    public async Task Sort_ByAmountAndByTitle()
    {
        await AddAsync("B grant", 5000, 10);
        await AddAsync("A grant", 9000, 20);

        Assert.That(await TitlesAsync(new ScholarshipFilter(Sort: "amount")), Is.EqualTo(new[] { "A grant", "B grant" }));
        Assert.That(await TitlesAsync(new ScholarshipFilter(Sort: "title")), Is.EqualTo(new[] { "A grant", "B grant" }));
        Assert.That(await TitlesAsync(new ScholarshipFilter()), Is.EqualTo(new[] { "B grant", "A grant" }));
    }

    [Test]
    public async Task NoFilter_ReturnsEverythingByDeadline()
    {
        await AddAsync("Second", 1, 20);
        await AddAsync("First", 1, 10);

        Assert.That((await Service().GetListAsync(true)).Select(item => item.Title), Is.EqualTo(new[] { "First", "Second" }));
        Assert.That(new ScholarshipFilter().IsEmpty, Is.True);
    }
}

public class ExportTests : FeatureTestBase
{
    private static ExportTable Sample()
    {
        var table = new ExportTable(new[] { "Name", "Remarks" });
        table.Rows.Add(new[] { "Ana \"Banana\" Cruz", "=HYPERLINK(\"http://evil\")" });
        table.Rows.Add(new[] { "Ben, Jr.", "R&D <ok>" });
        return table;
    }

    [Test]
    public void Csv_QuotesValuesAndNeutralisesFormulas()
    {
        var text = System.Text.Encoding.UTF8.GetString(ExportWriter.ToCsv(Sample()));

        Assert.That(text, Does.Contain("\"Ana \"\"Banana\"\" Cruz\""));
        Assert.That(text, Does.Contain("\"'=HYPERLINK("));
        Assert.That(text, Does.Contain("\"Ben, Jr.\""));
        Assert.That(text.TrimStart('\uFEFF'), Does.StartWith("\"Name\",\"Remarks\""));
    }

    [Test]
    public void Xlsx_IsAZipWithTheCellsAsText()
    {
        var bytes = ExportWriter.ToXlsx(Sample());

        using var zip = new ZipArchive(new MemoryStream(bytes));
        Assert.That(zip.Entries.Select(entry => entry.FullName),
            Is.SupersetOf(new[] { "[Content_Types].xml", "xl/workbook.xml", "xl/worksheets/sheet1.xml" }));

        using var reader = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        var sheet = reader.ReadToEnd();

        Assert.That(sheet, Does.Contain("t=\"inlineStr\""));
        Assert.That(sheet, Does.Contain("Ana &quot;Banana&quot; Cruz"));
        Assert.That(sheet, Does.Contain("R&amp;D &lt;ok&gt;"));
        Assert.That(sheet, Does.Not.Contain("<f>"));
        Assert.That(System.Xml.Linq.XDocument.Parse(sheet).Root, Is.Not.Null);
    }

    [Test]
    public void ColumnNames_GoPastZ()
    {
        var headers = Enumerable.Range(1, 28).Select(i => "H" + i);
        var table = new ExportTable(headers);

        using var zip = new ZipArchive(new MemoryStream(ExportWriter.ToXlsx(table)));
        using var reader = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        var sheet = reader.ReadToEnd();

        Assert.That(sheet, Does.Contain("r=\"Z1\""));
        Assert.That(sheet, Does.Contain("r=\"AA1\""));
        Assert.That(sheet, Does.Contain("r=\"AB1\""));
    }

    [Test]
    public async Task ReportService_ExportsOneRowPerApplication()
    {
        await AddProfileAsync(StudentId);
        var scholarship = await AddScholarshipAsync();
        await ApplicationsWithMail().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        var table = await new ReportService(Db).ExportApplicationsAsync(null, null, null);

        Assert.That(table.Headers, Does.Contain("Application no."));
        Assert.That(table.Rows, Has.Count.EqualTo(1));
        Assert.That(table.Rows[0], Does.Contain("Academic Grant"));
        Assert.That(table.Rows[0], Does.Contain("2025-04611-MN-0"));
    }

    [Test]
    public async Task ReportService_BuildsTotalsAndStudentCount()
    {
        await AddProfileAsync(StudentId);
        var scholarship = await AddScholarshipAsync();
        var application = (await ApplicationsWithMail().ApplyAsync(scholarship.ScholarshipId, StudentId, Today)).Application!;
        await ApplicationsWithMail().UpdateStatusAsync(application.ApplicationId, ApplicationStatuses.Approved, null, AdminId, null);

        var report = await new ReportService(Db).BuildAsync(null, null, null);

        Assert.That(report.Total, Is.EqualTo(1));
        Assert.That(report.Approved, Is.EqualTo(1));
        Assert.That(report.RegisteredStudents, Is.EqualTo(2));
        Assert.That(report.ApprovalRate, Is.EqualTo(100.0));
    }
}

public class MovedServiceTests : FeatureTestBase
{
    [Test]
    public async Task Dashboard_AdminCountsOpenScholarshipsAndPendingApplications()
    {
        await AddProfileAsync(StudentId);
        var open = await AddScholarshipAsync(deadline: Today.AddDays(5));
        await AddScholarshipAsync(deadline: Today.AddDays(-2));
        await ApplicationsWithMail().ApplyAsync(open.ScholarshipId, StudentId, Today);

        var model = await new DashboardService(Db).BuildAdminAsync("Admin", Today);

        Assert.That(model.TotalScholarships, Is.EqualTo(2));
        Assert.That(model.OpenCount, Is.EqualTo(1));
        Assert.That(model.ClosingSoonCount, Is.EqualTo(1));
        Assert.That(model.ClosedCount, Is.EqualTo(1));
        Assert.That(model.PendingApplications, Is.EqualTo(1));
        Assert.That(model.StudentCount, Is.EqualTo(2));
        Assert.That(model.ReviewQueue, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Dashboard_StudentSeesOwnApplicationsAndMatches()
    {
        await AddProfileAsync(StudentId);
        var scholarship = await AddScholarshipAsync(deadline: Today.AddDays(10));
        await AddScholarshipAsync(deadline: Today.AddDays(20));
        await ApplicationsWithMail().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        var model = await new DashboardService(Db).BuildStudentAsync(StudentId, "Ana Test", "Ana", Today);

        Assert.That(model.FirstName, Is.EqualTo("Ana"));
        Assert.That(model.OpenCount, Is.EqualTo(2));
        Assert.That(model.ActiveApplications, Is.EqualTo(1));
        Assert.That(model.EligibleCount, Is.EqualTo(2));
        Assert.That(model.Profile, Is.Not.Null);
    }

    [Test]
    public async Task SavedScholarships_SaveListAndUnsave()
    {
        var scholarship = await AddScholarshipAsync();
        var draft = await AddScholarshipAsync(status: PublicationStatuses.Draft);
        var service = new SavedScholarshipService(Db);

        Assert.That(await service.SaveAsync(StudentId, scholarship.ScholarshipId), Is.True);
        Assert.That(await service.SaveAsync(StudentId, scholarship.ScholarshipId), Is.True);
        Assert.That(await service.SaveAsync(StudentId, draft.ScholarshipId), Is.False);
        Assert.That(await service.GetListAsync(StudentId), Has.Count.EqualTo(1));

        await service.UnsaveAsync(StudentId, scholarship.ScholarshipId);

        Assert.That(await service.GetListAsync(StudentId), Is.Empty);
    }

    [Test]
    public async Task Announcements_PostingAlertsEveryStudentAndDeleteRemovesTheImage()
    {
        var service = new AnnouncementService(Db, Notifications());
        var announcement = new Announcement { Title = "Apply now", Body = "Open until March." };
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0, 0, 0, 0, 0 };

        await service.CreateAsync(announcement, AdminId, new NewImage(png, "image/png"), id => "/Announcements/Details/" + id);

        Assert.That(await NotificationCountAsync(StudentId, NotificationKinds.Announcement), Is.EqualTo(1));
        Assert.That(await NotificationCountAsync(OtherStudentId, NotificationKinds.Announcement), Is.EqualTo(1));
        Assert.That(await service.GetImageAsync(announcement.AnnouncementId), Is.Not.Null);

        Assert.That(await service.UpdateAsync(announcement.AnnouncementId, "New title", "New body", null, removeImage: true), Is.True);
        Assert.That((await service.FindAsync(announcement.AnnouncementId))!.Title, Is.EqualTo("New title"));
        Assert.That(await service.GetImageAsync(announcement.AnnouncementId), Is.Null);

        Assert.That(await service.DeleteAsync(announcement.AnnouncementId), Is.True);
        Assert.That(await service.DeleteAsync(announcement.AnnouncementId), Is.False);
        Assert.That(await Db.StoredImages.CountAsync(), Is.EqualTo(0));
    }

    [Test]
    public async Task StudentDirectory_ListsStudentsOnlyWithTheirProfiles()
    {
        await AddProfileAsync(StudentId);

        var rows = await new StudentDirectoryService(Db).GetRowsAsync();

        Assert.That(rows, Has.Count.EqualTo(2));
        Assert.That(rows.Count(row => row.HasProfile), Is.EqualTo(1));
        Assert.That(rows.Select(row => row.Email), Does.Contain("ana@example.org"));
        Assert.That(rows.Select(row => row.Email), Does.Not.Contain("admin@example.org"));
    }

    [Test]
    public async Task Inbox_OpenMarksReadAndMarkAllReadClearsTheRest()
    {
        var notifications = Notifications();
        notifications.Add(StudentId, NotificationKinds.Match, "One", "m", "/x");
        notifications.Add(StudentId, NotificationKinds.Match, "Two", "m", "/y");
        await Db.SaveChangesAsync();

        var inbox = await notifications.GetInboxAsync(StudentId);
        Assert.That(inbox, Has.Count.EqualTo(2));

        Assert.That(await notifications.OpenAsync(OtherStudentId, inbox[0].NotificationId), Is.Null);
        Assert.That((await notifications.OpenAsync(StudentId, inbox[0].NotificationId))!.IsRead, Is.True);
        Assert.That(await notifications.CountUnreadAsync(StudentId), Is.EqualTo(1));

        await notifications.MarkAllReadAsync(StudentId);

        Assert.That(await notifications.CountUnreadAsync(StudentId), Is.EqualTo(0));
    }
}


public class StudentVerificationTests : FeatureTestBase
{
    private StudentDirectoryService Directory() => new(Db);

    [Test]
    public async Task Directory_ShowsTheStudentsRealEnrollmentStatus()
    {
        var profile = await AddProfileAsync(StudentId, enrollment: "Enrolled");

        var row = (await Directory().GetRowsAsync()).Single(item => item.UserId == StudentId);

        Assert.That(row.StudentProfileId, Is.EqualTo(profile.StudentProfileId));
        Assert.That(row.EnrollmentStatus, Is.EqualTo("Enrolled"));
        Assert.That(row.EnrolledSchoolYear, Is.EqualTo("2026-2027"));
        Assert.That(row.EnrolledSemester, Is.EqualTo("1st Semester"));
    }

    [Test]
    public async Task Directory_StudentWithoutProfileIsNotEnrolled()
    {
        var row = (await Directory().GetRowsAsync()).Single(item => item.UserId == StudentId);
        Assert.That(row.HasProfile, Is.False);
        Assert.That(row.EnrollmentStatus, Is.EqualTo("Not Enrolled"));
    }

    [Test]
    public async Task UpdateEnrollment_SavesStatusAndTerm()
    {
        var profile = await AddProfileAsync(StudentId, enrollment: "Not Enrolled");

        var error = await Directory().UpdateEnrollmentAsync(profile.StudentProfileId, "LOA", "2026-2027", "2nd Semester");

        Assert.That(error, Is.Null);
        var saved = await Db.StudentProfiles.AsNoTracking().SingleAsync();
        Assert.That(saved.EnrollmentStatus, Is.EqualTo("LOA"));
        Assert.That(saved.EnrolledSemester, Is.EqualTo("2nd Semester"));
    }

    [Test]
    public async Task UpdateEnrollment_NotEnrolledClearsTheTerm()
    {
        var profile = await AddProfileAsync(StudentId);
        await Directory().UpdateEnrollmentAsync(profile.StudentProfileId, "Not Enrolled", null, null);
        var saved = await Db.StudentProfiles.AsNoTracking().SingleAsync();
        Assert.That(saved.EnrollmentStatus, Is.EqualTo("Not Enrolled"));
        Assert.That(saved.EnrolledSchoolYear, Is.Null);
    }

    [TestCase("Maybe", "2026-2027", "1st Semester")]
    [TestCase("Enrolled", null, "1st Semester")]
    [TestCase("Enrolled", "2026-2027", "")]
    public async Task UpdateEnrollment_RejectsBadInput(string status, string? year, string? semester)
    {
        var profile = await AddProfileAsync(StudentId);
        Assert.That(await Directory().UpdateEnrollmentAsync(profile.StudentProfileId, status, year, semester), Is.Not.Null);
    }

    [Test]
    public async Task ExistingStudentsAreVerifiedByDefault()
    {
        var row = (await Directory().GetRowsAsync()).First();
        Assert.That(row.VerificationStatus, Is.EqualTo(StudentVerification.Verified));
    }

    [Test]
    public async Task Verify_SavesStatusAndNotifiesTheStudent()
    {
        var user = await Db.Users.FindAsync(StudentId);
        user!.VerificationStatus = StudentVerification.Pending;
        await Db.SaveChangesAsync();

        Assert.That(await Directory().SetVerificationAsync(StudentId, StudentVerification.Verified), Is.True);

        Assert.That((await Db.Users.AsNoTracking().SingleAsync(u => u.Id == StudentId)).VerificationStatus, Is.EqualTo("Verified"));
        Assert.That(await Db.Notifications.CountAsync(n => n.UserId == StudentId && n.Title.Contains("verified")), Is.EqualTo(1));
    }

    [Test]
    public async Task Verify_RejectsUnknownStatusOrStudent()
    {
        Assert.That(await Directory().SetVerificationAsync(StudentId, "Whatever"), Is.False);
        Assert.That(await Directory().SetVerificationAsync("nobody", StudentVerification.Verified), Is.False);
    }

    [TestCase(StudentVerification.Pending, "verify that you are enrolled")]
    [TestCase(StudentVerification.Rejected, "could not be verified")]
    public async Task Apply_IsBlockedUntilTheStudentIsVerified(string status, string expected)
    {
        var profile = await AddProfileAsync(StudentId);
        var scholarship = await AddScholarshipAsync(deadline: Today.AddDays(5));
        (await Db.Users.FindAsync(StudentId))!.VerificationStatus = status;
        await Db.SaveChangesAsync();

        var result = await ApplicationsWithMail().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        Assert.That(result.Outcome, Is.EqualTo(ApplyOutcome.Blocked));
        Assert.That(result.Message, Does.Contain(expected));
        Assert.That(await Db.Applications.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Apply_WorksOnceVerified()
    {
        await AddProfileAsync(StudentId);
        var scholarship = await AddScholarshipAsync(deadline: Today.AddDays(5));
        (await Db.Users.FindAsync(StudentId))!.VerificationStatus = StudentVerification.Pending;
        await Db.SaveChangesAsync();
        await Directory().SetVerificationAsync(StudentId, StudentVerification.Verified);

        var result = await ApplicationsWithMail().ApplyAsync(scholarship.ScholarshipId, StudentId, Today);

        Assert.That(result.Outcome, Is.EqualTo(ApplyOutcome.Submitted));
    }

    [Test]
    public async Task Dashboard_CountsStudentsAwaitingVerification()
    {
        (await Db.Users.FindAsync(StudentId))!.VerificationStatus = StudentVerification.Pending;
        await Db.SaveChangesAsync();
        var model = await new DashboardService(Db).BuildAdminAsync("Admin", Today);
        Assert.That(model.PendingVerificationCount, Is.EqualTo(1));
    }
}
