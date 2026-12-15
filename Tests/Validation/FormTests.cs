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
        builder.Services.AddControllersWithViews();
        builder.Services.AddRazorPages();
        app = builder.Build();
        app.UseRouting();
        app.UseAuthentication();
        app.Use(async (ctx, next) =>
        {
            if (ctx.Request.Path.StartsWithSegments("/StudentProfiles"))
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
        using var page = await client.GetAsync(uri);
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
        return (int)result.StatusCode;
    }

    private static Dictionary<string,string> Registration(string password) => new()
    {
        ["Input.FirstName"] = "Ana", ["Input.LastName"] = "Cruz",
        ["Input.Email"] = "ana@example.org", ["Input.Password"] = password,
        ["Input.ConfirmPassword"] = password
    };

    private const string Register = "/Identity/Account/Register";

    [TestCase("Abcd1!x")]
    [TestCase("abcdefgh1!")]
    [TestCase("ABCDEFGH1!")]
    [TestCase("Abcdefgh!")]
    [TestCase("Abcdefg1")]
    [TestCase("Abcdefg1 ")]
    public async Task RejectWeakPassword(string password)
    {
        var fields = Registration(password);

        var result = await Post(Register, fields);

        Assert.That(result, Is.EqualTo(200));
        Assert.That(await db.Users.CountAsync(), Is.EqualTo(1));
    }

    [TestCase("Input.Email", "bad-address")]
    [TestCase("Input.ConfirmPassword", "Different1!")]
    [TestCase("Input.LastName", "Cruz4")]
    public async Task RejectInvalidRegistration(string key, string value)
    {
        var fields = Registration("Abcdef1!");
        fields[key] = value;

        var result = await Post(Register, fields);

        Assert.That(result, Is.EqualTo(200));
        Assert.That(await db.Users.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task RegisterOnceAndRejectDuplicateEmail()
    {
        var fields = Registration("Abcdef1!");

        var first = await Post(Register, fields);
        fields["Input.Email"] = "ANA@example.org";
        var duplicate = await Post(Register, fields);

        Assert.That(first, Is.EqualTo(302));
        Assert.That(duplicate, Is.EqualTo(200));
        Assert.That(await db.UserRoles.CountAsync(), Is.EqualTo(1));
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
}
