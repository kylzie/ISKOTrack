using System.Security.Claims;
using System.Text.RegularExpressions;
using ISKOTrack.Data;
using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;

namespace ISKOTrack.Tests;

// "Sign in with Google" lets an existing student in; it never creates an account.
public class GoogleLoginTests
{
    private SqliteConnection connection = null!;
    private WebApplication app = null!;
    private HttpClient client = null!;
    private const string Login = "/Identity/Account/Login?accountType=Student";

    private async Task Start(bool google)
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
        if (google)
            builder.Services.AddAuthentication().AddGoogle(o => { o.ClientId = "test-id"; o.ClientSecret = "test-secret"; });
        builder.Services.AddSingleton<Microsoft.AspNetCore.Identity.UI.Services.IEmailSender>(new TestInbox());
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<EmailCodes>();
        builder.Services.AddScoped<AccountLookup>();
        builder.Services.AddMemoryCache();
        builder.Services.AddScoped<NotificationService>();
        builder.Services.AddControllersWithViews();
        builder.Services.AddRazorPages();
        app = builder.Build();
        app.UseRouting();
        app.UseAuthentication();
        // Test-only: pretend Google already answered by planting the external cookie.
        app.MapGet("/test-google", async (HttpContext ctx, string email) =>
        {
            var identity = new ClaimsIdentity(new[] {
                new Claim(ClaimTypes.NameIdentifier, "google-sub-1"), new Claim(ClaimTypes.Email, email)
            }, "Google");
            var props = new AuthenticationProperties();
            props.Items["LoginProvider"] = "Google";
            await ctx.SignInAsync(IdentityConstants.ExternalScheme, new ClaimsPrincipal(identity), props);
            return Results.Ok();
        });
        app.UseAuthorization();
        app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
        app.MapRazorPages();
        await app.StartAsync();
        client = app.GetTestClient();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.EnsureCreatedAsync();
        db.Roles.AddRange(new IdentityRole("Student") { NormalizedName = "STUDENT" },
                          new IdentityRole("Admin") { NormalizedName = "ADMIN" });
        await db.SaveChangesAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var ana = new ApplicationUser { UserName = "ana@gmail.com", Email = "ana@gmail.com", EmailConfirmed = true, FirstName = "Ana", LastName = "Cruz" };
        await users.CreateAsync(ana, "Passw0rd!x1"); await users.AddToRoleAsync(ana, "Student");
        var boss = new ApplicationUser { UserName = "boss@gmail.com", Email = "boss@gmail.com", EmailConfirmed = true, FirstName = "B", LastName = "B" };
        await users.CreateAsync(boss, "Passw0rd!x1"); await users.AddToRoleAsync(boss, "Admin");
    }

    [TearDown]
    public async Task Stop()
    {
        client?.Dispose();
        if (app != null) await app.DisposeAsync();
        if (connection != null) await connection.DisposeAsync();
    }

    private async Task<HttpResponseMessage> Callback(string email)
    {
        using var planted = await client.GetAsync("/test-google?email=" + Uri.EscapeDataString(email));
        var cookies = string.Join("; ", planted.Headers.GetValues("Set-Cookie").Select(c => c.Split(';')[0]));
        var request = new HttpRequestMessage(HttpMethod.Get, "/Identity/Account/Login?handler=GoogleCallback&accountType=Student");
        request.Headers.Add("Cookie", cookies);
        return await client.SendAsync(request);
    }

    private static bool SignedIn(HttpResponseMessage r) =>
        r.Headers.TryGetValues("Set-Cookie", out var c) &&
        c.Any(v => v.StartsWith(".AspNetCore.Identity.Application=") && !v.Contains("expires=Thu, 01 Jan 1970"));

    [Test]
    public async Task NoGoogleButtonUntilConfigured()
    {
        await Start(google: false);
        Assert.That(await client.GetStringAsync(Login), Does.Not.Contain("google-signin"));
    }

    [Test]
    public async Task StudentLoginShowsGoogleButtonButAdminLoginDoesNot()
    {
        await Start(google: true);
        Assert.That(await client.GetStringAsync(Login), Does.Contain("google-signin"));
        Assert.That(await client.GetStringAsync("/Identity/Account/Login?accountType=Faculty"), Does.Not.Contain("google-signin"));
    }

    [Test]
    public async Task GoogleButtonSendsStudentToGoogle()
    {
        await Start(google: true);
        using var page = await client.GetAsync(Login);
        var html = await page.Content.ReadAsStringAsync();
        var token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/Identity/Account/Login?handler=Google&accountType=Student") {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token })
        };
        request.Headers.Add("Cookie", page.Headers.GetValues("Set-Cookie").First(v => v.Contains("Antiforgery")).Split(';')[0]);
        using var result = await client.SendAsync(request);
        Assert.That((int)result.StatusCode, Is.EqualTo(302));
        var location = result.Headers.Location!.ToString();
        Assert.That(location, Does.StartWith("https://accounts.google.com/"));
        Assert.That(location, Does.Contain("client_id=test-id"));
        Assert.That(location, Does.Contain("signin-google"));
    }

    [Test]
    public async Task RegisteredStudentSignsInWithGoogle()
    {
        await Start(google: true);
        using var result = await Callback("ana@gmail.com");
        Assert.That((int)result.StatusCode, Is.EqualTo(302));
        Assert.That(SignedIn(result), Is.True);
    }

    [Test]
    public async Task GoogleEmailIsMatchedWithoutCaseSensitivity()
    {
        await Start(google: true);
        using var result = await Callback("Ana@Gmail.com");
        Assert.That(SignedIn(result), Is.True);
    }

    [TestCase("stranger@gmail.com")]   // nobody registered with this Gmail
    [TestCase("boss@gmail.com")]       // an admin account is not a student account
    public async Task UnregisteredOrNonStudentGoogleAccountIsRejected(string email)
    {
        await Start(google: true);
        using var result = await Callback(email);
        Assert.That((int)result.StatusCode, Is.EqualTo(200));
        Assert.That(SignedIn(result), Is.False);
        Assert.That(await result.Content.ReadAsStringAsync(), Does.Contain("not a registered student account"));
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Users.CountAsync(), Is.EqualTo(2)); // no account was created
    }

    [Test]
    public async Task CallbackWithoutGoogleAnswerShowsAnError()
    {
        await Start(google: true);
        using var result = await client.GetAsync("/Identity/Account/Login?handler=GoogleCallback&accountType=Student");
        Assert.That((int)result.StatusCode, Is.EqualTo(200));
        Assert.That(await result.Content.ReadAsStringAsync(), Does.Contain("did not finish"));
    }

    [Test]
    public async Task GoogleSignInIsOffWhenNotConfigured()
    {
        await Start(google: false);
        using var result = await client.GetAsync("/Identity/Account/Login?handler=GoogleCallback&accountType=Student");
        Assert.That((int)result.StatusCode, Is.EqualTo(404));
    }
}
