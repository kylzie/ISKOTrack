using System.Security.Claims;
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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.Http;

var root = Path.Combine(Path.GetTempPath(), "isko-secure-test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(Path.Combine(root, "wwwroot", "uploads", "application-documents", "1"));
var filename = Guid.NewGuid().ToString("N") + ".pdf";
var oldUrl = "/uploads/application-documents/1/" + filename;
var publicFile = Path.Combine(root, "wwwroot", "uploads", "application-documents", "1", filename);
var content = System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\nTest fixture");
await File.WriteAllBytesAsync(publicFile, content);
await File.WriteAllTextAsync(Path.Combine(root, "wwwroot", "style.css"), "body{}");
using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
await connection.OpenAsync();
var builder = WebApplication.CreateBuilder(new WebApplicationOptions {
    ApplicationName = typeof(PrivateDocumentAccessMiddleware).Assembly.GetName().Name,
    ContentRootPath = root, WebRootPath = Path.Combine(root, "wwwroot")
});
builder.Logging.ClearProviders();
builder.WebHost.UseTestServer();
builder.Services.AddDbContext<ApplicationDbContext>(o => o.UseSqlite(connection));
builder.Services.AddDefaultIdentity<ApplicationUser>().AddRoles<IdentityRole>().AddEntityFrameworkStores<ApplicationDbContext>();
builder.Services.AddControllersWithViews();
var app = builder.Build();
app.UseMiddleware<PrivateDocumentAccessMiddleware>();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.Use(async (context, next) => {
    var id = context.Request.Headers["TestUser"].ToString();
    if (id != "")
        context.User = new ClaimsPrincipal(new ClaimsIdentity(new[] {
            new Claim(ClaimTypes.NameIdentifier, id), new Claim(ClaimTypes.Name, id),
            new Claim(ClaimTypes.Role, id == "admin" ? "Admin" : "Student")
        }, IdentityConstants.ApplicationScheme));
    await next(context);
});
app.UseAuthorization();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
await app.StartAsync();
await using var scope = app.Services.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
await db.Database.EnsureCreatedAsync();
db.Users.AddRange(new ApplicationUser { Id = "alice", UserName = "alice" }, new ApplicationUser { Id = "bob", UserName = "bob" });
var profile = new StudentProfile { UserId = "alice", StudentNumber = "1", Campus = "x", College = "x", Program = "x", IncomeBracket = "x" };
var scholarship = new Scholarship { Title = "x", Provider = "x", Deadline = DateTime.UtcNow.AddDays(1) };
db.StudentProfiles.Add(profile);
db.Scholarships.Add(scholarship);
await db.SaveChangesAsync();
var application = new ScholarshipApplication { StudentProfileId = profile.StudentProfileId, ScholarshipId = scholarship.ScholarshipId };
db.Applications.Add(application);
db.ScholarshipRequirements.AddRange(
    new ScholarshipRequirement { ScholarshipId = scholarship.ScholarshipId, Name = "First" },
    new ScholarshipRequirement { ScholarshipId = scholarship.ScholarshipId, Name = "Second" },
    new ScholarshipRequirement { ScholarshipId = scholarship.ScholarshipId, Name = "Missing" });
await db.SaveChangesAsync();
var requirements = await db.ScholarshipRequirements.OrderBy(x => x.RequirementId).ToListAsync();
foreach (var requirement in requirements)
    db.ApplicationDocuments.Add(new ApplicationDocument {
        ApplicationId = application.ApplicationId, RequirementId = requirement.RequirementId,
        OriginalFileName = "example.pdf", ContentType = "application/pdf", FileSizeBytes = content.Length,
        StoredFilePath = requirement.Name == "Missing"
            ? "/uploads/application-documents/1/00000000000000000000000000000000.pdf" : oldUrl
    });
await db.SaveChangesAsync();
db.ChangeTracker.Clear();
HttpClient User(string id) { var client = app.GetTestClient(); client.DefaultRequestHeaders.Add("TestUser", id); return client; }
var alice = User("alice"); var bob = User("bob"); var admin = User("admin");
int checks = 0;
void Expect(bool ok, string name) { if (!ok) throw new Exception("FAILED: " + name); checks++; Console.WriteLine("PASS " + name); }
Expect((int)(await app.GetTestClient().GetAsync(oldUrl)).StatusCode == 404, "legacy direct URL blocked");
Expect((int)(await alice.GetAsync(oldUrl)).StatusCode == 404, "authenticated direct URL blocked");
Expect((int)(await alice.GetAsync(oldUrl.ToUpperInvariant())).StatusCode == 404, "case variation blocked");
Expect((int)(await alice.GetAsync(oldUrl.Replace("/uploads/", "/uploads//"))).StatusCode == 404, "repeated slash blocked");
Expect((int)(await alice.GetAsync(oldUrl.Replace("/uploads/", "/uploads/%2f"))).StatusCode == 404, "encoded separator blocked");
Expect((int)(await alice.GetAsync(oldUrl.Replace("/application-documents/", "/other/../application-documents/"))).StatusCode == 404, "normalized traversal blocked");
Expect((int)(await alice.GetAsync("/style.css")).StatusCode == 200, "other static files available");
var first = await db.ApplicationDocuments.AsNoTracking().OrderBy(x => x.ApplicationDocumentId).FirstAsync();
var ownerDownload = await alice.GetAsync("/ApplicationDocuments/Download/" + first.ApplicationDocumentId);
Expect((await ownerDownload.Content.ReadAsByteArrayAsync()).SequenceEqual(content), "owner can download legacy file");
var denied = await bob.GetAsync("/ApplicationDocuments/Download/" + first.ApplicationDocumentId);
Expect((int)denied.StatusCode == 403 || denied.Headers.Location?.ToString().Contains("AccessDenied") == true, "other student denied");
Expect((int)(await admin.GetAsync("/ApplicationDocuments/Download/" + first.ApplicationDocumentId)).StatusCode == 200, "admin can download legacy file");
await LegacyDocumentMigration.MoveAsync(db, app.Environment, NullLogger.Instance);
var rows = await db.ApplicationDocuments.AsNoTracking().OrderBy(x => x.ApplicationDocumentId).ToListAsync();
Expect(rows[0].StoredFilePath.StartsWith("/private-application-documents/"), "legacy record migrated");
Expect(rows[0].StoredFilePath == rows[1].StoredFilePath, "shared references migrated together");
Expect(rows[2].StoredFilePath.Contains("00000000000000000000000000000000"), "missing file record preserved");
Expect(!File.Exists(publicFile), "public copy removed after database update");
var privateFile = Path.Combine(root, "App_Data", "application-documents", Path.GetFileName(rows[0].StoredFilePath));
Expect((await File.ReadAllBytesAsync(privateFile)).SequenceEqual(content), "private file matches original");
Expect((await (await alice.GetAsync("/ApplicationDocuments/Download/" + first.ApplicationDocumentId)).Content.ReadAsByteArrayAsync()).SequenceEqual(content), "owner can download migrated file");
Expect((int)(await app.GetTestClient().GetAsync(rows[0].StoredFilePath)).StatusCode == 404, "private path not served");
await LegacyDocumentMigration.MoveAsync(db, app.Environment, NullLogger.Instance);
Expect(File.Exists(privateFile) && (await db.ApplicationDocuments.AsNoTracking().FirstAsync()).StoredFilePath == rows[0].StoredFilePath, "migration retry is safe");
var failureName = Guid.NewGuid().ToString("N") + ".pdf";
var failureUrl = "/uploads/application-documents/1/" + failureName;
var failureFile = Path.Combine(root, "wwwroot", "uploads", "application-documents", "1", failureName);
await File.WriteAllBytesAsync(failureFile, content);
var failureRequirement = new ScholarshipRequirement { ScholarshipId = scholarship.ScholarshipId, Name = "Failure fixture" };
db.ScholarshipRequirements.Add(failureRequirement);
await db.SaveChangesAsync();
db.ApplicationDocuments.Add(new ApplicationDocument {
    ApplicationId = application.ApplicationId, RequirementId = failureRequirement.RequirementId,
    OriginalFileName = "example.pdf", ContentType = "application/pdf", FileSizeBytes = content.Length,
    StoredFilePath = failureUrl
});
await db.SaveChangesAsync();
await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER fail_document_update BEFORE UPDATE OF StoredFilePath ON ApplicationDocuments BEGIN SELECT RAISE(ABORT, 'test failure'); END;");
await LegacyDocumentMigration.MoveAsync(db, app.Environment, NullLogger.Instance);
Expect(File.Exists(failureFile) && await db.ApplicationDocuments.AsNoTracking().AnyAsync(d => d.StoredFilePath == failureUrl), "database failure preserves old file and record");
await db.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_document_update");
await LegacyDocumentMigration.MoveAsync(db, app.Environment, NullLogger.Instance);
Expect(!File.Exists(failureFile) && !await db.ApplicationDocuments.AsNoTracking().AnyAsync(d => d.StoredFilePath == failureUrl), "failed migration succeeds on retry");
var requirementForValidation = new ScholarshipRequirement { AllowedFileTypes = "pdf", MaxFileSizeBytes = 100 };
IFormFile MakeFile(string name, byte[] bytes) => new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", name);
Expect(await DocumentValidation.ValidateAsync(MakeFile("valid.pdf", content), requirementForValidation) == null, "valid PDF accepted");
Expect(await DocumentValidation.ValidateAsync(MakeFile("fake.pdf", new byte[16]), requirementForValidation) != null, "invalid file signature rejected");
Expect(await DocumentValidation.ValidateAsync(MakeFile("file.exe", content), requirementForValidation) != null, "unsupported extension rejected");
Expect(await DocumentValidation.ValidateAsync(MakeFile("large.pdf", new byte[101]), requirementForValidation) != null, "configured size limit enforced");
Expect(await DocumentValidation.ValidateAsync(MakeFile("empty.pdf", Array.Empty<byte>()), requirementForValidation) != null, "empty file rejected");
Console.WriteLine($"Passed {checks} checks");
await app.StopAsync();
Directory.Delete(root, true);
