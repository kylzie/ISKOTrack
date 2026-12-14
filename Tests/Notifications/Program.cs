using System.Security.Claims;
using System.Text.RegularExpressions;
using ISKOTrack.Controllers;
using ISKOTrack.Data;
using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// Run an isolated MVC TestServer. No production database, network listener, or real user is involved.
using var cnn = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
cnn.Open();
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    ApplicationName = typeof(NotificationsController).Assembly.GetName().Name,
    ContentRootPath = Directory.GetCurrentDirectory()
});
builder.Logging.ClearProviders();
builder.WebHost.UseTestServer();
builder.Services.AddDbContext<ApplicationDbContext>(o => o.UseSqlite(cnn));
builder.Services.AddDefaultIdentity<ApplicationUser>().AddRoles<IdentityRole>().AddEntityFrameworkStores<ApplicationDbContext>();
builder.Services.AddControllersWithViews();
var app = builder.Build();
app.UseRouting();
app.UseAuthentication();
// Give each in-memory client a distinct identity. This middleware is excluded from the web project.
app.Use(async (ctx, next) =>
{
    var id = ctx.Request.Headers["TestUser"].ToString();
    if (id != "") ctx.User = new ClaimsPrincipal(new ClaimsIdentity(new[] {
       new Claim(ClaimTypes.NameIdentifier,id), new Claim(ClaimTypes.Name,id),
       new Claim(ClaimTypes.Role,id=="admin" ? "Admin":"Student")
    }, IdentityConstants.ApplicationScheme));
    await next(ctx);
});
app.UseAuthorization();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.MapRazorPages();
await app.StartAsync();
await using var scope = app.Services.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
await db.Database.EnsureCreatedAsync();
var now = DateTimeOffset.UtcNow;
var today = ScholarshipReminders.PhilippineDate(now);
foreach (var id in new[] { "alice", "bob", "admin", "new" }) db.Users.Add(new ApplicationUser { Id = id, UserName = id });
db.StudentProfiles.AddRange(new StudentProfile { UserId = "alice", StudentNumber = "1", YearLevel = 2, College = "CCIS", Gwa = 1.25M },
    new StudentProfile { UserId = "bob", StudentNumber = "2", YearLevel = 3, Gwa = 2.25M });
db.Scholarships.AddRange(new Scholarship { Title = "TES", Deadline = today.AddDays(7) },
    new Scholarship { Title = "Expired", Deadline = today.AddDays(-1) },
    new Scholarship { Title = "STEM", Deadline = today.AddDays(20), EligibilityCriteria = [new EligibilityCriterion { Field = "Gwa", Operator = "<=", RequiredValue = "1.75" }] });
await db.SaveChangesAsync();
db.ScholarshipRequirements.Add(new ScholarshipRequirement { ScholarshipId = 1, Name = "Grades" });
await db.SaveChangesAsync();
db.ChangeTracker.Clear();
int count = 0;
void Expect(bool result, string name)
{
    if (!result) throw new Exception("FAILED " + name);
    count++; Console.WriteLine("PASS " + name);
}
HttpClient User(string name)
{
    var client = app.GetTestClient();
    client.DefaultRequestHeaders.Add("TestUser", name);
    return client;
}
var a = User("alice"); var b = User("bob"); var admin = User("admin");
async Task<HttpResponseMessage> Post(HttpClient user, string uri, Dictionary<string, string> form, int expected = 302)
{
    var get = await user.GetAsync(user == admin ? "/Applications" : "/Notifications");
    var page = await get.Content.ReadAsStringAsync();
    var token = Regex.Match(page, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
    if (!token.Success) throw new Exception("No CSRF token. " + page[..Math.Min(page.Length, 300)]);
    form["__RequestVerificationToken"] = token.Groups[1].Value;
    var message = new HttpRequestMessage(HttpMethod.Post, uri) { Content = new FormUrlEncodedContent(form) };
    message.Headers.Add("Cookie", get.Headers.GetValues("Set-Cookie").First(v => v.Contains("Antiforgery")).Split(';')[0]);
    var response = await user.SendAsync(message);
    if ((int)response.StatusCode != expected) throw new Exception($"POST {uri}: {response.StatusCode}");
    return response;
}
Expect((await app.GetTestClient().GetAsync("/Notifications")).Headers.Location!.ToString().Contains("Login"), "anonymous login challenge");
Expect((await admin.GetAsync("/Notifications")).Headers.Location!.ToString().Contains("AccessDenied"), "admin forbidden");
Expect((await User("new").GetStringAsync("/Notifications")).Contains("Set up your student profile"), "missing profile");
Expect((await a.GetStringAsync("/Notifications")).Contains("No notifications here yet."), "empty student inbox");
Expect((int)(await a.PostAsync("/Notifications/ReadAll", null)).StatusCode == 400, "antiforgery enforced");
await Post(a, "/Applications/Create", new() { { "scholarshipId", "2" } });
Expect(!db.Applications.Any(), "late submission blocked");
await Post(a, "/Applications/Create", new() { { "scholarshipId", "1" } });
Expect(db.Notifications.Single().ApplicationId == 1, "submission creates linked notice");
Expect((await admin.GetStringAsync("/AdminNotifications")).Contains("TES"), "admin inbox lists application");
Expect((await a.GetAsync("/AdminNotifications")).Headers.Location!.ToString().Contains("AccessDenied"), "student cannot access admin inbox");
await Post(admin, "/AdminNotifications/Open/1", new());
Expect(db.AdminApplicationReads.AsNoTracking().Count() == 1, "admin read receipt saved");
await Post(admin, "/AdminNotifications/Open/1", new());
Expect(db.AdminApplicationReads.AsNoTracking().Count() == 1, "repeated open creates no duplicate");
Expect((await a.GetStringAsync("/Applications")).Contains("visually-hidden\"> unread"), "navbar unread badge");
Expect(!(await b.GetStringAsync("/Notifications")).Contains("TES"), "recipient isolation");
await Post(b, "/Notifications/Read/1", new(), 404);
Expect(db.Notifications.AsNoTracking().Single().ReadAtUtc == null, "other student cannot read");
await Post(admin, "/Applications/UpdateStatus", new() { { "id", "1" }, { "status", "Rejected" } });
Expect(db.Notifications.Count() == 1, "rejection requires remarks");
for (int i = 0; i < 2; i++) await Post(admin, "/Applications/UpdateStatus", new() { { "id", "1" }, { "status", "Under Review" }, { "adminRemarks", "Welcome <b>ok</b>" } });
Expect(db.Notifications.Count() == 2, "repeat application review deduplicated");
var inbox = await a.GetStringAsync("/Notifications?filter=status");
Expect(inbox.Contains("Welcome &lt;b&gt;ok&lt;/b&gt;"), "remarks HTML encoded");
var read = await Post(a, "/Notifications/Read/2", new() { { "open", "true" } });
Expect(read.Headers.Location!.ToString() == "/Applications/Details/1", "open application link");
db.ApplicationDocuments.Add(new ApplicationDocument { ApplicationId = 1, RequirementId = 1, OriginalFileName = "sample.pdf", ContentType = "application/pdf", StoredFilePath = "sample", FileSizeBytes = 10 });
await db.SaveChangesAsync(); db.ChangeTracker.Clear();
await Post(admin, "/ApplicationDocuments/Review", new() { { "id", "1" }, { "status", "Rejected" } });
Expect(db.Notifications.Count() == 2, "document rejection requires remarks");
for (int i = 0; i < 2; i++) await Post(admin, "/ApplicationDocuments/Review", new() { { "id", "1" }, { "status", "Rejected" }, { "adminRemarks", "Recheck PDF" } });
Expect(db.Notifications.Count() == 3 && (await a.GetStringAsync("/Notifications")).Contains("Recheck PDF"), "document review once with remarks");
Expect((await Post(a, "/Notifications/Read/3", new() { { "open", "true" } })).Headers.Location!.ToString().Contains("applicationId=1"), "document link");
await Post(admin, "/Announcements/Create", new() { { "Title", "Campus notice" }, { "Body", "Body" } });
Expect(db.Notifications.Count() == 5 && (await b.GetStringAsync("/Notifications?filter=announcements")).Contains("Campus notice"), "announcement to both profiles");
await Post(a, "/Notifications/ReadAll", new());
Expect(db.Notifications.Count(n => n.ReadAtUtc == null) == 1 && (await a.GetStringAsync("/Notifications?filter=unread")).Contains("caught up"), "read all affects only current profile");
await Post(a, "/Notifications/Preferences", new() { { "Preferences.Matches", "true" }, { "Preferences.SevenDays", "true" }, { "Preferences.Availability", "true" }, { "Preferences.StudentProfileId", "2" } });
Expect(db.NotificationPreferences.AsNoTracking().Single().StudentProfileId == 1, "preferences belong to caller");
await Post(admin, "/Applications/UpdateStatus", new() { { "id", "1" }, { "status", "Approved" } });
Expect(db.Notifications.Count() == 5, "disabled application updates respected");
db.SavedScholarships.Add(new SavedScholarship { ScholarshipId = 1, UserId = "alice" });
await db.SaveChangesAsync();
db.ChangeTracker.Clear();
for (int i = 0; i < 2; i++) await ScholarshipReminders.GenerateAsync(db, now);
Expect(db.Notifications.Count(n => n.Kind == NoticeKind.Deadline) == 1, "saved plus applied, two runs, one reminder");
Expect(db.Notifications.Count(n => n.Kind == NoticeKind.Match) == 1, "opt-in match");
await ScholarshipReminders.GenerateAsync(db, now.AddDays(4));
Expect(db.Notifications.Count(n => n.Kind == NoticeKind.Deadline) == 1, "three-day reminder disabled");
db.SavedScholarships.Add(new SavedScholarship { ScholarshipId = 1, UserId = "bob" });
await db.SaveChangesAsync();
await ScholarshipReminders.GenerateAsync(db, now.AddDays(6));
Expect(db.Notifications.Count(n => n.Kind == NoticeKind.Deadline && n.StudentProfileId == 2) == 1, "one-day reminder for saved scholarship");
await ScholarshipReminders.GenerateAsync(db, now.AddDays(8));
Expect(db.Notifications.Count(n => n.Kind == NoticeKind.Availability) == 2, "one closure notice per profile");
Expect(ScholarshipReminders.PhilippineDate(DateTimeOffset.Parse("2026-12-14T16:00:00Z")).Day == 15, "Philippine midnight");
await Post(admin, "/Announcements/Delete/1", new());
Expect(db.Notifications.Count(n => n.Kind == NoticeKind.Announcement) == 0, "deleted announcement removed from inbox");
for (int i = 0; i < 21; i++) db.Notifications.Add(new Notification { StudentProfileId = 1, Kind = NoticeKind.Application, Message = "History " + i, ApplicationId = 1 });
await db.SaveChangesAsync();
var second = await a.GetStringAsync("/Notifications?filter=status&pageNumber=2");
Expect(second.Contains("Previous") && second.Contains("History 0"), "paginated status filter");
Expect((int)(await a.GetAsync("/Notifications?filter=fake")).StatusCode == 400, "invalid filter rejected");
var details = await admin.GetStringAsync("/Applications/Details/1");
Expect(details.Contains("selected=\"selected\" value=\"Approved\"") ||
 details.Contains("value=\"Approved\" selected=\"selected\""), "correct application selection");
Expect((await admin.GetStringAsync("/ApplicationDocuments?applicationId=1")).Contains("value=\"Rejected\" selected=\"selected\""), "correct document selection");
var date = today.AddDays(30).ToString("yyyy-MM-dd");
await Post(admin, "/Scholarships/Create", new() {
    { "Title", "Draft Test" }, { "Provider", "Provider" }, { "Deadline", date },
    { "PublicationStatus", "Draft" }
});
var draft = await db.Scholarships.AsNoTracking().SingleAsync(s => s.Title == "Draft Test");
Expect(!(await a.GetStringAsync("/Scholarships")).Contains("Draft Test"), "draft hidden from student");
Expect((await admin.GetStringAsync("/Scholarships")).Contains("Draft Test"), "draft visible to admin");
Expect((int)(await a.GetAsync($"/Scholarships/Details/{draft.ScholarshipId}")).StatusCode == 404, "draft details blocked");
await Post(a, "/Applications/Create", new() { { "scholarshipId", draft.ScholarshipId.ToString() } });
Expect(!await db.Applications.AnyAsync(x => x.ScholarshipId == draft.ScholarshipId), "draft application blocked");
await Post(admin, $"/Scholarships/Edit/{draft.ScholarshipId}", new() {
    { "ScholarshipId", draft.ScholarshipId.ToString() }, { "Title", "Draft Test" },
    { "Provider", "Provider" }, { "Deadline", date }, { "PublicationStatus", "Active" }
});
Expect((await a.GetStringAsync("/Scholarships")).Contains("Draft Test"), "active visible to student");
await Post(b, "/SavedScholarships/Save", new() { { "scholarshipId", draft.ScholarshipId.ToString() } });
await Post(admin, $"/Scholarships/Edit/{draft.ScholarshipId}", new() {
    { "ScholarshipId", draft.ScholarshipId.ToString() }, { "Title", "Draft Test" },
    { "Provider", "Provider" }, { "Deadline", date }, { "PublicationStatus", "Inactive" }
});
Expect(!(await a.GetStringAsync("/Scholarships")).Contains("Draft Test"), "inactive hidden from student list");
Expect(await db.Notifications.AsNoTracking().AnyAsync(n => n.StudentProfileId == 2 &&
    n.ScholarshipId == draft.ScholarshipId && n.Kind == NoticeKind.Availability), "saved student notified of inactive scholarship");
Expect((await b.GetStringAsync($"/Scholarships/Details/{draft.ScholarshipId}")).Contains("Inactive"), "saved student can view inactive scholarship");
Expect((int)(await a.GetAsync($"/Scholarships/Details/{draft.ScholarshipId}")).StatusCode == 404, "other student cannot view inactive scholarship");
await Post(b, "/Applications/Create", new() { { "scholarshipId", draft.ScholarshipId.ToString() } });
Expect(!await db.Applications.AnyAsync(x => x.ScholarshipId == draft.ScholarshipId), "inactive application blocked");
Console.WriteLine($"Passed {count} checks");
await app.StopAsync();
