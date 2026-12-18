# ISKOTrack

ISKOTrack is a scholarship tracking system for PUP students. Students find scholarships they qualify for, apply, upload their documents and follow their application status. Admins post scholarships, review applications and documents, and see reports.

Built with **ASP.NET Core 8 MVC**, **Entity Framework Core** (SQL Server), **ASP.NET Core Identity** and **NUnit**.

## Features

**Students**
- Register with a PUP webmail (`@iskolarngbayan.pup.edu.ph`) and a personal Gmail, confirmed with a one-time email code
- Create, edit and delete a student profile (student number, campus, college, program, year level, GWA, income bracket, enrollment status)
- Browse and save scholarships, with an eligibility match against their profile
- Filter the scholarship list by college, minimum award amount and deadline, and sort it by deadline, amount or title
- Apply to a scholarship (blocked past the deadline, before it opens, when not eligible, or when already applied)
- Upload required documents (PDF or image, checked by file content, 5 MB limit)
- Track application status and get notifications in the app
- Get an email when an application is approved or rejected
- Get an alert (in the app and by email) when a new scholarship matches their profile
- Get a reminder (in the app and by email) a few days before a scholarship they saved or match closes

**Admins**
- Create, edit, publish and delete scholarships, with requirements and eligibility criteria
- Review applications (Under Review, Approved, Rejected) with remarks
- Approve or reject each uploaded document
- Post announcements and scholarships with an optional poster or info graphic (PNG, JPG or WebP, up to 2 MB)
- Send deadline reminders now with one button (they also go out automatically)
- Dashboard and reports, with the application list exported to CSV or Excel (.xlsx)

## Project structure

| Folder | What is in it |
|---|---|
| `Controllers/` | MVC controllers. They handle requests and call services. |
| `Services/` | Business logic behind interfaces (see below) |
| `Models/` | Entity classes and view models |
| `Data/` | `ApplicationDbContext` and EF Core migrations |
| `Views/` | Razor views |
| `Areas/Identity/` | Login, registration and email code pages |
| `Tests/Validation/` | NUnit test project |

## SOLID and dependency injection

Controllers do not hold the business rules. They depend on interfaces, and `Program.cs` decides which class is used:

```csharp
builder.Services.AddScoped<IScholarshipService, ScholarshipService>();
builder.Services.AddScoped<IApplicationService, ApplicationService>();
builder.Services.AddScoped<IStudentProfileService, StudentProfileService>();
builder.Services.AddScoped<IDocumentService, DocumentService>();
builder.Services.AddScoped<IFileStore, LocalFileStore>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IAnnouncementService, AnnouncementService>();
builder.Services.AddScoped<IScholarshipAlertService, ScholarshipAlertService>();
builder.Services.AddScoped<IMailNotifier, MailNotifier>();
```

Almost all database access is behind services now. The one controller that still talks to `ApplicationDbContext` directly is `ScholarshipRequirementsController` (document requirements and their template files).

- **Single responsibility:** each service owns one area (scholarships, applications, profiles, documents, file storage).
- **Dependency inversion:** controllers receive `IApplicationService`, `IDocumentService` and so on through their constructor, not concrete classes.
- **Open/closed:** uploaded files go through `IFileStore`, so storage could move to the cloud by adding a new class without changing `DocumentService`.

## Getting started

### Requirements
- .NET 8 SDK
- SQL Server LocalDB (installed with Visual Studio)
- Visual Studio 2022 or the `dotnet` CLI

### 1. Clone and restore
```bash
git clone https://github.com/kylzie/ISKOTrack.git
cd ISKOTrack
dotnet restore
```

### 2. Database
The connection string in `appsettings.json` uses LocalDB:
```
Server=(localdb)\mssqllocaldb;Database=ISKOTrack;Trusted_Connection=True;MultipleActiveResultSets=true
```
Create the database:
```bash
dotnet tool install --global dotnet-ef   # once
dotnet ef database update
```

### 3. User secrets
Passwords are kept out of the repository with User Secrets. Run these in the project folder:
```bash
dotnet user-secrets set "SeedAdminEmail" "admin@example.com"
dotnet user-secrets set "SeedAdminPassword" "<a strong password>"

dotnet user-secrets set "Smtp:Host" "smtp.gmail.com"
dotnet user-secrets set "Smtp:Port" "587"
dotnet user-secrets set "Smtp:Username" "<sender gmail address>"
dotnet user-secrets set "Smtp:Password" "<gmail app password>"
dotnet user-secrets set "Smtp:From" "<sender gmail address>"
```
The admin account is created on first run. Without `SeedAdminPassword` the app still runs but no admin is created.

### 4. Run
```bash
dotnet run
```
Or press F5 in Visual Studio.

## Deploying to Azure

The app runs on Azure App Service with an Azure SQL database. Nothing secret is stored in the repository: set these in the App Service **Environment variables** page instead.

| Setting | Example | Purpose |
|---|---|---|
| Connection string `DefaultConnection` (type SQLAzure) | from the Azure SQL "Connection strings" page | Database |
| `Database__MigrateOnStartup` | `true` | Creates or updates the tables when the app starts |
| `Uploads__Root` | `D:\home\data\iskotrack` | Keeps uploaded documents outside the deployed files, so redeploying doesn't delete them |
| `SeedAdminEmail`, `SeedAdminPassword` | your admin login | Creates the admin account on first start |
| `Smtp__Host`, `Smtp__Port`, `Smtp__Username`, `Smtp__Password`, `Smtp__From` | Gmail settings | Sends login codes and notification emails |
| `Reminders__Enabled` | `true` (default) | Turns the automatic deadline reminders on or off |
| `Reminders__DaysBefore` | `3` (default) | How many days before the deadline students are reminded |
| `App__BaseUrl` | `https://your-site.azurewebsites.net` | Optional. Used for the buttons in emails sent by the automatic reminders |
| `Authentication__Google__ClientId`, `Authentication__Google__ClientSecret` | from Google Cloud | Optional. Shows "Sign in with Google" for students who already registered. Needs both. Redirect URI: `https://your-site.azurewebsites.net/signin-google` |

Poster images are stored in the database, so they survive redeploys without any extra setting.

Azure SQL connections can drop briefly (and the free tier pauses after 15 minutes idle), so the app retries database calls automatically.

## Running the tests

```bash
dotnet test ISKOTrack.sln
```

The tests use an in-memory SQLite database, so they do not touch your real database. There are 201 tests covering:
- Scholarship create, edit and delete
- Applying: past deadline, not yet open, not eligible, not enrolled, duplicate, no profile
- Application list and details access (students only see their own)
- Application status changes and cancelling
- Student profile create, edit, delete and student number rules
- Document upload, replace, delete and review, plus file type and size checks
- The eligibility matcher
- Approval and rejection emails, new-match alerts and deadline reminders (sent once per student)
- Scholarship list filters and sorting
- CSV and Excel export (quoting, formula safety, valid .xlsx file)
- Poster image upload checks (file content, size) and replace or remove
- Dashboard, report, announcement, saved scholarship and student list services
- Form validation, login and registration flows

## Screenshots

### Public pages
| Home | Login |
|---|---|
| ![Home](docs/screenshots/home.png) | ![Login](docs/screenshots/login.png) |

### Student
| Dashboard | Scholarships with filters |
|---|---|
| ![Student dashboard](docs/screenshots/student-dashboard.png) | ![Scholarships](docs/screenshots/student-scholarships.png) |

| Scholarship details | My applications |
|---|---|
| ![Scholarship details](docs/screenshots/scholarship-details.png) | ![Applications](docs/screenshots/student-applications.png) |

![Notifications](docs/screenshots/student-notifications.png)

### Admin
| Dashboard | Scholarship management |
|---|---|
| ![Admin dashboard](docs/screenshots/admin-dashboard.png) | ![Scholarships](docs/screenshots/admin-scholarships.png) |

| Edit scholarship (with poster) | Review an application |
|---|---|
| ![Edit scholarship](docs/screenshots/admin-scholarship-edit.png) | ![Review application](docs/screenshots/admin-application-review.png) |

| Reports and export | Announcements |
|---|---|
| ![Reports](docs/screenshots/admin-reports.png) | ![Announcements](docs/screenshots/announcements.png) |

### On a phone and by email
| Phone menu | Phone login | Code email |
|---|---|---|
| ![Phone menu](docs/screenshots/phone-menu.png) | ![Phone login](docs/screenshots/phone-login-register.png) | ![Code email](docs/screenshots/otp-email.png) |

## Team

**GROUP 10 - ISKOTRACK**
- QA Tester: Ella Mae V. Dela Rosa
- Business Analyst: Johnmiel DC. Bernardo
- Documentation: Rheajoy P. Manzano
- Scrum Master: Louella Miel E. Cruz

Developers:
- Backend: Louella Miel E. Cruz
- Frontend: Ella Mae Dela Rosa
