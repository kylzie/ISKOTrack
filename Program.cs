using ISKOTrack.Models;
using ISKOTrack.Data;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString, sql =>
        // Azure SQL can drop a connection for a moment; retry instead of failing the request.
        sql.EnableRetryOnFailure()));

builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddDefaultIdentity<ApplicationUser>(AccountPolicy.Configure)
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>();

builder.Services.AddMemoryCache();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<IScholarshipService, ScholarshipService>();
builder.Services.AddScoped<IApplicationService, ApplicationService>();
builder.Services.AddScoped<IStudentProfileService, StudentProfileService>();
builder.Services.AddScoped<IDocumentService, DocumentService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IEligibilityService, EligibilityService>();
builder.Services.AddScoped<IAnnouncementService, AnnouncementService>();
builder.Services.AddScoped<ISavedScholarshipService, SavedScholarshipService>();
builder.Services.AddScoped<IStudentDirectoryService, StudentDirectoryService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IMailNotifier, MailNotifier>();
builder.Services.AddScoped<IScholarshipAlertService, ScholarshipAlertService>();
builder.Services.AddHostedService<DeadlineReminderWorker>();
// Uploads go under wwwroot by default. On Azure, set Uploads:Root to a folder that survives
// redeploys, such as D:\home\data\iskotrack (Windows) or /home/data/iskotrack (Linux).
builder.Services.AddScoped<IFileStore>(services =>
{
    var root = builder.Configuration["Uploads:Root"];

    return string.IsNullOrWhiteSpace(root)
        ? new LocalFileStore(services.GetRequiredService<IWebHostEnvironment>())
        : new LocalFileStore(root);
});

// "Sign in with Google" for students who are already registered. It only appears when both
// settings exist: Authentication:Google:ClientId and Authentication:Google:ClientSecret
// (Azure: Authentication__Google__ClientId / Authentication__Google__ClientSecret).
if (builder.Configuration["Authentication:Google:ClientId"] is { Length: > 0 } googleId &&
    builder.Configuration["Authentication:Google:ClientSecret"] is { Length: > 0 } googleSecret)
{
    builder.Services.AddAuthentication().AddGoogle(options =>
    {
        options.ClientId = googleId;
        options.ClientSecret = googleSecret;
    });
}

// One-time codes for registration and login (sent through the Smtp settings in User Secrets)
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IEmailSender, RelayEmailSender>();
builder.Services.AddSingleton<EmailCodes>();
builder.Services.AddScoped<AccountLookup>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.AddPolicy("verification", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddControllersWithViews();

var app = builder.Build();

// Create the database tables on startup when Database:MigrateOnStartup is true (used on Azure).
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var migrateScope = app.Services.CreateScope();
    await migrateScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
}

// Roles and the admin account are needed in every environment, not only on this PC.
{
    using var scope = app.Services.CreateScope();

    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    var userManager = scope.ServiceProvider
        .GetRequiredService<UserManager<ApplicationUser>>();

    foreach (var roleName in new[] { "Admin", "Student" })
    {
        if (!await roleManager.RoleExistsAsync(roleName))
        {
            var result = await roleManager.CreateAsync(new IdentityRole(roleName));

            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not create the {roleName} role. " +
                    string.Join(", ", result.Errors.Select(error => error.Description)));
            }
        }
    }

    var adminEmail = app.Configuration["SeedAdminEmail"];
    var adminPassword = app.Configuration["SeedAdminPassword"];

    if (!string.IsNullOrWhiteSpace(adminEmail))
    {
        var email = adminEmail.Trim();
        var admin = await userManager.FindByEmailAsync(email);

        if (admin == null && string.IsNullOrWhiteSpace(adminPassword))
        {
            app.Logger.LogWarning(
                "The admin account was not created. Add SeedAdminPassword to User Secrets (or the host's app settings).");
        }
        else if (admin == null)
        {
            admin = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true
            };

            var createResult = await userManager.CreateAsync(admin, adminPassword!);

            if (!createResult.Succeeded)
            {
                throw new InvalidOperationException(
                    "Could not create the Admin account. " +
                    string.Join(", ", createResult.Errors.Select(error => error.Description)));
            }
        }

        if (admin != null && !await userManager.IsInRoleAsync(admin, "Admin"))
        {
            var result = await userManager.AddToRoleAsync(admin, "Admin");

            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    "Could not assign the Admin role. " +
                    string.Join(", ", result.Errors.Select(error => error.Description)));
            }
        }
    }
}

if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/uploads"))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    await next();
});

app.UseStaticFiles();

app.UseRouting();
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapRazorPages();

app.Run();
