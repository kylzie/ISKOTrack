using System.Security.Claims;
using System.Text.RegularExpressions;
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
using NUnit.Framework;

namespace ISKOTrack.Tests;

public class FormTests
{
    private SqliteConnection connection = null!;
    private WebApplication app = null!;
    private HttpClient client = null!;
    private IServiceScope scope = null!;
    private ApplicationDbContext db = null!;

    private sealed class TestTime : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private readonly TestTime time = new();
    private TestInbox inbox = null!;
    private const string StudentEmail = "ana@gmail.com";
    private const string PupEmail = "ana@iskolarngbayan.pup.edu.ph";

    [SetUp]
    public async Task Start()
    {
        connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions {
            ApplicationName = typeof(ApplicationDbContext).Assembly.GetName().Name
        });
        builder.Logging.ClearProviders();
        builder.WebHost.UseTestServer();
        builder.Services.AddDbContext<ApplicationDbContext>(o => o.UseSqlite(connection));
        builder.Services.AddDefaultIdentity<ApplicationUser>(AccountPolicy.Configure)
            .AddRoles<IdentityRole>().AddEntityFrameworkStores<ApplicationDbContext>();
        inbox = new TestInbox();
        builder.Services.AddSingleton<Microsoft.AspNetCore.Identity.UI.Services.IEmailSender>(inbox);
        builder.Services.AddSingleton<TimeProvider>(time);
        builder.Services.AddSingleton<EmailCodes>();
        builder.Services.AddScoped<AccountLookup>();
        builder.Services.AddMemoryCache();
        builder.Services.AddScoped<NotificationService>(); // used by the notification bell
        builder.Services.AddScoped<IScholarshipService, ScholarshipService>();
        builder.Services.AddScoped<IApplicationService, ApplicationService>();
        builder.Services.AddScoped<IStudentProfileService, StudentProfileService>();
        builder.Services.AddScoped<IDocumentService, DocumentService>();
        builder.Services.AddScoped<IFileStore, LocalFileStore>();
        builder.Services.AddControllersWithViews();
        builder.Services.AddRazorPages();
        app = builder.Build();
        app.UseRouting();
        app.UseAuthentication();
        app.Use(async (ctx, next) =>
        {
            if (ctx.Request.Path.StartsWithSegments("/StudentProfiles") ||
                ctx.Request.Path.StartsWithSegments("/Identity/Account/Manage"))
                ctx.User = new ClaimsPrincipal(new ClaimsIdentity(new[] {
                    new Claim(ClaimTypes.NameIdentifier, "student"),
                    new Claim(ClaimTypes.Name, "Student"),
                    new Claim(ClaimTypes.Role, "Student")
                }, IdentityConstants.ApplicationScheme));
            await next(ctx);
        });
        app.UseAuthorization();
        app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
        app.MapRazorPages();
        await app.StartAsync();
        client = app.GetTestClient();
        scope = app.Services.CreateScope();
        db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new ApplicationUser { Id = "student", UserName = "student" });
        db.Roles.Add(new IdentityRole("Student") { NormalizedName = "STUDENT" });
        await db.SaveChangesAsync();
    }

    [TearDown]
    public async Task Stop()
    {
        client.Dispose();
        scope.Dispose();
        await app.DisposeAsync();
        await connection.DisposeAsync();
    }

    private async Task<int> Post(string uri, Dictionary<string,string> fields)
    {
        using var page = await client.GetAsync(uri == "/Verification/Send" ? Register : uri);
        page.EnsureSuccessStatusCode();
        var html = await page.Content.ReadAsStringAsync();
        fields["__RequestVerificationToken"] = Regex.Match(html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, uri) {
            Content = new FormUrlEncodedContent(fields)
        };
        request.Headers.Add("Cookie", page.Headers.GetValues("Set-Cookie")
            .First(v => v.Contains("Antiforgery")).Split(';')[0]);
        using var result = await client.SendAsync(request);
        lastLocation = result.Headers.Location?.ToString();
        lastCookies = result.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies.ToList() : new();
        return (int)result.StatusCode;
    }

    private string? lastLocation;
    private List<string> lastCookies = new();

    private async Task<Dictionary<string,string>> Registration(string password)
    {
        await scope.ServiceProvider.GetRequiredService<EmailCodes>().SendAsync("registration", StudentEmail);
        return new()
    {
        ["Input.StudentNumber"] = "2025-12345-mn-0", ["Input.PupWebmail"] = PupEmail,
        ["Input.FirstName"] = "Ana", ["Input.LastName"] = "Cruz",
        ["Input.Email"] = StudentEmail, ["Code"] = inbox.Code, ["Input.Password"] = password,
        ["Input.ConfirmPassword"] = password, ["Input.AgreeToPrivacy"] = "true"
    };

    }

    private const string Register = "/Identity/Account/Register?accountType=Student";

    [TestCase("Login")]
    [TestCase("Register")]
    public async Task ChooseRoleBeforeCredentials(string page)
    {
        var html = await client.GetStringAsync("/Identity/Account/" + page + "?returnUrl=%2FScholarships");
        Assert.That(html, Does.Contain("id=\"role-heading\"")); // the role choice screen
        Assert.That(html, Does.Contain("accountType=Student").And.Contain("accountType=Faculty"));
        Assert.That(html, Does.Contain("returnUrl="));
        Assert.That(html, Does.Not.Contain("type=\"password\""));
    }

    [TestCase("Login", "Student")]
    [TestCase("Login", "Faculty")]
    [TestCase("Register", "Student")]
    public async Task SelectedRoleFlowsToFormAndCodeRequest(string page, string role)
    {
        var html = await client.GetStringAsync($"/Identity/Account/{page}?accountType={role}");
        Assert.That(html, Does.Match($"<form[^>]*action=\"[^\"]*accountType={role}"));
        Assert.That(html, Does.Contain($"data-account-type=\"{role}\""));
        Assert.That(html, Does.Contain("Choose another role").And.Contain("Send code"));
    }

    [TestCase("")]
    [TestCase("null")]
    [TestCase("Unknown")]
    public async Task MissingRoleDoesNotReportSuccess(string role)
    {
        var status = await Post("/Verification/Send", new() {
            ["identifier"] = StudentEmail, ["purpose"] = "login", ["accountType"] = role
        });
        Assert.That(status, Is.EqualTo(400));
        Assert.That(inbox.Sent, Is.Zero);
    }

    [TestCase("login")]
    [TestCase("registration")]
    public async Task CodeIsNotSentToAPupWebmail(string purpose)
    {
        var status = await Post("/Verification/Send", new() {
            ["identifier"] = PupEmail, ["purpose"] = purpose, ["accountType"] = "Student"
        });
        Assert.That(status, Is.EqualTo(400));
        Assert.That(inbox.Sent, Is.Zero);
    }

    [Test]
    public async Task LoginWithAPupWebmailShowsAMessage()
    {
        using var page = await client.GetAsync("/Identity/Account/Login?accountType=Student");
        var html = await page.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("Do not use your PUP webmail"));
        var token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/Identity/Account/Login?accountType=Student") {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> {
                ["Identifier"] = PupEmail, ["Password"] = "Abcdef1!", ["Code"] = "123456", ["__RequestVerificationToken"] = token })
        };
        request.Headers.Add("Cookie", page.Headers.GetValues("Set-Cookie").First(v => v.Contains("Antiforgery")).Split(';')[0]);
        using var result = await client.SendAsync(request);
        Assert.That((int)result.StatusCode, Is.EqualTo(200));
        Assert.That(await result.Content.ReadAsStringAsync(), Does.Contain("Do not log in with your PUP webmail"));
    }

    [Test]
    public async Task RegistrationShowsTheWebmailNoteAndStartsPending()
    {
        var html = await client.GetStringAsync(Register);
        Assert.That(html, Does.Contain("The webmail must end with @iskolarngbayan.pup.edu.ph"));
        Assert.That(await Post(Register, await Registration("Abcdef1!")), Is.EqualTo(302));
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Email == StudentEmail);
        Assert.That(user.VerificationStatus, Is.EqualTo(StudentVerification.Pending));
    }

    [Test]
    public async Task FacultyRegistrationProvidesInstructionsOnly()
    {
        var html = await client.GetStringAsync("/Identity/Account/Register?accountType=Faculty");
        Assert.That(html, Does.Contain("Contact the office").And.Contain("Choose another role"));
        Assert.That(html, Does.Not.Contain("registerForm"));
        Assert.That(await Post("/Verification/Send", new() {
            ["purpose"]="registration", ["identifier"]=StudentEmail, ["accountType"]="Faculty"
        }), Is.EqualTo(400));
        Assert.That(inbox.Sent, Is.Zero);
    }

    [Test]
    public async Task StudentCannotUseFacultyLogin()
    {
        Assert.That(await Post(Register, await Registration("Abcdef1!")), Is.EqualTo(302));
        await Post("/Verification/Send", new() {
            ["purpose"]="login", ["accountType"]="Faculty", ["identifier"]=StudentEmail
        });
        Assert.That(inbox.Sent, Is.EqualTo(1));
        await Post("/Verification/Send", new() {
            ["purpose"]="login", ["accountType"]="Student", ["identifier"]=StudentEmail
        });
        Assert.That(inbox.Sent, Is.EqualTo(2));
        var fields = new Dictionary<string,string> {
            ["Identifier"]=StudentEmail, ["Password"]="Abcdef1!", ["Code"]=inbox.Code
        };
        Assert.That(await Post("/Identity/Account/Login?accountType=Faculty", fields), Is.EqualTo(200));
        Assert.That(await Post("/Identity/Account/Login?accountType=Student", fields), Is.EqualTo(302));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task VerifyEmailAndLoginOnce(bool byNumber)
    {
        var fields = await Registration("Abcdef1!");
        Assert.That(await Post(Register, fields), Is.EqualTo(302));
        var student = await db.Users.SingleAsync(u => u.Email == StudentEmail);
        Assert.That(student.EmailConfirmed, Is.True);
        Assert.That(student.RegisteredStudentNumber, Is.EqualTo("2025-12345-MN-0"));
        Assert.That(student.PupWebmail, Is.EqualTo(PupEmail));
        var identifier = byNumber ? "2025-12345-MN-0" : StudentEmail;
        const string login = "/Identity/Account/Login?accountType=Student";
        var credentials = new Dictionary<string, string> {
            ["Identifier"] = identifier, ["Password"] = "Abcdef1!", ["Code"] = inbox.Code
        };
        Assert.That(await Post(login, credentials), Is.EqualTo(200));
        Assert.That(await Post("/Verification/Send", new() { ["purpose"]="login", ["accountType"]="Student", ["identifier"]=identifier }), Is.EqualTo(200));
        Assert.That(inbox.Sent, Is.EqualTo(2));
        Assert.That(inbox.Recipient, Is.EqualTo(StudentEmail).IgnoreCase);
        credentials["Code"] = inbox.Code;
        credentials["Password"] = "Wrong1!x";
        Assert.That(await Post(login, credentials), Is.EqualTo(200));
        credentials["Password"] = "Abcdef1!";
        Assert.That(await Post(login, credentials), Is.EqualTo(302));
        Assert.That(await Post(login, credentials), Is.EqualTo(200));
    }

    [Test]
    public async Task AdminWithConfirmedEmailCanSignInWithCode()
    {
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = new ApplicationUser { Email = "admin@example.org", UserName = "admin@example.org", EmailConfirmed = true };
        db.Roles.Add(new IdentityRole("Admin") { NormalizedName = "ADMIN" });
        await db.SaveChangesAsync();
        Assert.That((await users.CreateAsync(admin, "AdminTest1!")).Succeeded, Is.True);
        Assert.That((await users.AddToRoleAsync(admin, "Admin")).Succeeded, Is.True);

        await Post("/Verification/Send", new() { ["purpose"]="login", ["accountType"]="Student", ["identifier"]=admin.Email });
        Assert.That(inbox.Sent, Is.Zero);
        await Post("/Verification/Send", new() { ["purpose"]="login", ["accountType"]="Faculty", ["identifier"]=admin.Email });
        var result = await Post("/Identity/Account/Login?accountType=Faculty", new() {
            ["Identifier"]=admin.Email, ["Password"]="AdminTest1!", ["Code"]=inbox.Code
        });

        Assert.That(inbox.Sent, Is.EqualTo(1));
        Assert.That(result, Is.EqualTo(302));
    }

    [Test]
    public async Task RegistrationRequiresGmailCode()
    {
        var fields = await Registration("Abcdef1!");
        fields.Remove("Code");
        Assert.That(await Post(Register, fields), Is.EqualTo(200));
        Assert.That(await Post("/Verification/Send", new() {
            ["accountType"]="Student", ["identifier"]="fake@example.org", ["purpose"]="registration" }), Is.EqualTo(400));
        Assert.That(await db.UserRoles.CountAsync(), Is.Zero);
    }

    [TestCase("Abcd1!x")]
    [TestCase("abcdefgh1!")]
    [TestCase("ABCDEFGH1!")]
    [TestCase("Abcdefgh!")]
    [TestCase("Abcdefg1")]
    [TestCase("Abcdefg1 ")]
    public async Task RejectWeakPassword(string password)
    {
        var fields = await Registration(password);

        var result = await Post(Register, fields);

        Assert.That(result, Is.EqualTo(200));
        Assert.That(await db.Users.CountAsync(), Is.EqualTo(1));
    }

    [TestCase("Input.StudentNumber", "")]
    [TestCase("Input.StudentNumber", "123")]
    [TestCase("Input.PupWebmail", "test@gmail.com")]
    [TestCase("Input.PupWebmail", "")]
    [TestCase("Input.Email", PupEmail)]
    [TestCase("Input.Email", "bad-address")]
    [TestCase("Input.ConfirmPassword", "Different1!")]
    [TestCase("Input.AgreeToPrivacy", "false")]
    [TestCase("Input.LastName", "Cruz4")]
    public async Task RejectInvalidRegistration(string key, string value)
    {
        var fields = await Registration("Abcdef1!");
        fields[key] = value;

        var result = await Post(Register, fields);

        Assert.That(result, Is.EqualTo(200));
        Assert.That(await db.Users.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task RegisterOnceAndRejectDuplicateEmail()
    {
        var fields = await Registration("Abcdef1!");

        var first = await Post(Register, fields);
        fields["Input.Email"] = StudentEmail.ToUpperInvariant();
        fields["Input.StudentNumber"] = "2025-22222-MN-0";
        fields["Input.PupWebmail"] = "other@iskolarngbayan.pup.edu.ph";
        time.Now = time.Now.AddMinutes(1);
        await scope.ServiceProvider.GetRequiredService<EmailCodes>().SendAsync("registration", StudentEmail);
        fields["Code"] = inbox.Code;
        var duplicate = await Post(Register, fields);

        Assert.That(first, Is.EqualTo(302));
        Assert.That(duplicate, Is.EqualTo(200));
        Assert.That(await db.UserRoles.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task RegistrationSignsInAndOpensStudentDashboard()
    {
        var fields = await Registration("Abcdef1!");

        var result = await Post(Register, fields);

        Assert.That(result, Is.EqualTo(302));
        Assert.That(lastLocation, Is.EqualTo("/Dashboard"));
        Assert.That(lastCookies, Has.Some.Contains(".AspNetCore.Identity.Application"));
    }

    private async Task<StudentProfile> AddOwnProfileAsync()
    {
        var profile = new StudentProfile {
            UserId = "student", StudentNumber = "2025-04611-MN-0", Campus = "Taguig",
            College = "CCIS", Program = "BSIT", YearLevel = 1, Gwa = 1.25m,
            IncomeBracket = "Below PHP 100,000"
        };
        db.StudentProfiles.Add(profile);
        await db.SaveChangesAsync();
        return profile;
    }

    [Test]
    public async Task DeleteProfileWithApplicationsIsBlocked()
    {
        // Arrange: the student's profile has one application
        var profile = await AddOwnProfileAsync();
        var scholarship = new Scholarship {
            Title = "Test Grant", Provider = "CHED", Deadline = DateTime.Today.AddDays(30)
        };
        db.Scholarships.Add(scholarship);
        await db.SaveChangesAsync();
        db.Applications.Add(new ScholarshipApplication {
            StudentProfileId = profile.StudentProfileId, ScholarshipId = scholarship.ScholarshipId
        });
        await db.SaveChangesAsync();

        // Act
        var result = await Post($"/StudentProfiles/Delete/{profile.StudentProfileId}",
            new() { ["StudentProfileId"] = profile.StudentProfileId.ToString() });

        // Assert: redirected with a message, not a server error, and the profile is kept
        Assert.That(result, Is.EqualTo(302));
        db.ChangeTracker.Clear();
        Assert.That(await db.StudentProfiles.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task DeleteProfileWithoutApplicationsSucceeds()
    {
        var profile = await AddOwnProfileAsync();

        var result = await Post($"/StudentProfiles/Delete/{profile.StudentProfileId}",
            new() { ["StudentProfileId"] = profile.StudentProfileId.ToString() });

        Assert.That(result, Is.EqualTo(302));
        db.ChangeTracker.Clear();
        Assert.That(await db.StudentProfiles.CountAsync(), Is.EqualTo(0));
    }

    [Test]
    public async Task EmailPageShowsLoginEmailWithoutChangeForm()
    {
        var user = await db.Users.SingleAsync(u => u.Id == "student");
        user.Email = StudentEmail;
        await db.SaveChangesAsync();

        var html = await client.GetStringAsync("/Identity/Account/Manage/Email");

        Assert.That(html, Does.Contain(StudentEmail));
        Assert.That(html, Does.Not.Contain("NewEmail"));
        Assert.That(html, Does.Not.Contain("ChangeEmail"));
    }

    [Test]
    public async Task DuplicateStudentNumberCannotCreateAnotherProfile()
    {
        db.Users.Add(new ApplicationUser { Id = "other", UserName = "other" });
        db.StudentProfiles.Add(new StudentProfile {
            UserId = "other", StudentNumber = "2025-04611-MN-0", Campus = "Taguig",
            College = "CCIS", Program = "BSIT", YearLevel = 1, Gwa = 1.25m,
            IncomeBracket = "Below PHP 100,000"
        });
        await db.SaveChangesAsync();

        var result = await Post("/StudentProfiles/Create", new() {
            ["StudentNumber"] = "2025-04611-mn-0", ["Campus"] = "Taguig", ["College"] = "CCIS",
            ["Program"] = "BSIT", ["YearLevel"] = "1", ["Gwa"] = "1.25",
            ["IncomeBracket"] = "Below PHP 100,000"
        });

        Assert.That(result, Is.EqualTo(200));
        Assert.That(await db.StudentProfiles.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task ProfileCreateAndEditRejectUnlistedValuesAndKeepMemberId()
    {
        var fields = new Dictionary<string,string> {
            ["StudentNumber"] = "2025-04611-mn-0", ["Campus"] = "Unknown", ["College"] = "CCIS",
            ["Program"] = "BSIT", ["YearLevel"] = "1", ["Gwa"] = "1.25",
            ["IncomeBracket"] = "Below PHP 100,000"
        };

        var invalidCreate = await Post("/StudentProfiles/Create", fields);
        fields["Campus"] = "Sta. Mesa";
        var create = await Post("/StudentProfiles/Create", fields);
        var original = await db.StudentProfiles.AsNoTracking().SingleAsync();
        fields["StudentProfileId"] = original.StudentProfileId.ToString();
        var edit = "/StudentProfiles/Edit/" + original.StudentProfileId;
        fields["College"] = "Invalid";
        var invalidEdit = await Post(edit, fields);
        var afterInvalid = await db.StudentProfiles.AsNoTracking().SingleAsync();
        fields["College"] = "CAF";
        var update = await Post(edit, fields);
        var saved = await db.StudentProfiles.AsNoTracking().SingleAsync();

        Assert.That(invalidCreate, Is.EqualTo(200));
        Assert.That(create, Is.EqualTo(302));
        Assert.That(invalidEdit, Is.EqualTo(200));
        Assert.That(afterInvalid.College, Is.EqualTo("CCIS"));
        Assert.That(update, Is.EqualTo(302));
        Assert.That(saved.College, Is.EqualTo("CAF"));
        Assert.That(saved.StudentNumber, Is.EqualTo("2025-04611-MN-0"));
        Assert.That(original.MemberId, Is.Not.Null.And.Not.Empty);
        Assert.That(saved.MemberId, Is.EqualTo(original.MemberId));
    }

    [Test]
    public async Task RegistrationSendsOnlyToGmail()
    {
        foreach (var email in new[] { PupEmail, StudentEmail })
            await Post("/Verification/Send", new() {
                ["accountType"]="Student", ["identifier"]=email, ["purpose"]="registration" });
        Assert.That(inbox.Sent, Is.EqualTo(1));
        Assert.That(inbox.Recipient, Is.EqualTo(StudentEmail).IgnoreCase);
    }

    [TestCase("Input.StudentNumber", "2025-22222-MN-0")]
    [TestCase("Input.PupWebmail", "other@iskolarngbayan.pup.edu.ph")]
    public async Task DifferentGmailCannotReuseStudentRecord(string key, string value)
    {
        var fields = await Registration("Abcdef1!");
        Assert.That(await Post(Register, fields), Is.EqualTo(302));
        fields[key] = value;
        fields["Input.Email"] = "other@gmail.com";
        await scope.ServiceProvider.GetRequiredService<EmailCodes>().SendAsync("registration", fields["Input.Email"]);
        fields["Code"] = inbox.Code;
        Assert.That(await Post(Register, fields), Is.EqualTo(200));
        Assert.That(await db.UserRoles.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task RegisteredNumberIsPrefilledAndCannotBeSwapped()
    {
        (await db.Users.SingleAsync()).RegisteredStudentNumber = "2025-12345-MN-0";
        await db.SaveChangesAsync();
        var html = await client.GetStringAsync("/StudentProfiles/Create");
        Assert.That(html, Does.Contain("2025-12345-MN-0").And.Contain("readonly"));
        Assert.That(await Post("/StudentProfiles/Create", new() {
            ["StudentNumber"]="2025-44444-MN-0", ["Campus"]="Sta. Mesa", ["College"]="CCIS",
            ["Program"]="BSIT", ["YearLevel"]="1", ["Gwa"]="1.25", ["IncomeBracket"]="Below PHP 100,000"
        }), Is.EqualTo(200));
        Assert.That(await db.StudentProfiles.AnyAsync(), Is.False);
    }

    [Test]
    public async Task PasswordResetUsesRegisteredGmail()
    {
        Assert.That(await Post(Register, await Registration("Abcdef1!")), Is.EqualTo(302));
        Assert.That(await Post("/Identity/Account/ForgotPassword", new() {
            ["Input.Email"] = StudentEmail
        }), Is.EqualTo(302));
        Assert.That(inbox.Sent, Is.EqualTo(2));
        Assert.That(inbox.Recipient, Is.EqualTo(StudentEmail).IgnoreCase);
    }

    [Test]
    public async Task ExistingPupAccountCannotBeClaimedByRegisteringANewGmail()
    {
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var existing = new ApplicationUser { Email = PupEmail, UserName = PupEmail, EmailConfirmed = true };
        Assert.That((await users.CreateAsync(existing, "Abcdef1!")).Succeeded, Is.True);
        Assert.That((await users.AddToRoleAsync(existing, "Student")).Succeeded, Is.True);
        Assert.That(await Post(Register, await Registration("Abcdef1!")), Is.EqualTo(200));
        await Post("/Verification/Send", new() {
            ["purpose"]="login", ["accountType"]="Student", ["identifier"]=PupEmail
        });
        // A code is never sent to a PUP webmail, even for an account that already uses one.
        Assert.That(inbox.Recipient, Is.Not.EqualTo(PupEmail).IgnoreCase);
        Assert.That(await db.UserRoles.CountAsync(), Is.EqualTo(1));
    }
}
