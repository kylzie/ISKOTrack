# ISKOTrack

ISKOTrack is a scholarship tracking system for PUP students. Students find scholarships they qualify for, apply, upload their documents and follow their application status. Admins post scholarships, review applications and documents, and see reports.

Built with **ASP.NET Core 8 MVC**, **Entity Framework Core** (SQL Server), **ASP.NET Core Identity** and **NUnit**.

## Features

**Students**
- Register with a PUP webmail (`@iskolarngbayan.pup.edu.ph`) and a personal Gmail, confirmed with a one-time email code
- Create, edit and delete a student profile (student number, campus, college, program, year level, GWA, income bracket, enrollment status)
- Browse and save scholarships, with an eligibility match against their profile
- Apply to a scholarship (blocked past the deadline, before it opens, when not eligible, or when already applied)
- Upload required documents (PDF or image, checked by file content, 5 MB limit)
- Track application status and get notifications

**Admins**
- Create, edit, publish and delete scholarships, with requirements and eligibility criteria
- Review applications (Under Review, Approved, Rejected) with remarks
- Approve or reject each uploaded document
- Post announcements
- Dashboard and reports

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
```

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
| `Smtp__Host`, `Smtp__Port`, `Smtp__Username`, `Smtp__Password`, `Smtp__From` | Gmail settings | Sends login and registration codes |

Azure SQL connections can drop briefly (and the free tier pauses after 15 minutes idle), so the app retries database calls automatically.

## Running the tests

```bash
dotnet test ISKOTrack.sln
```

The tests use an in-memory SQLite database, so they do not touch your real database. There are 157 tests covering:
- Scholarship create, edit and delete
- Applying: past deadline, not yet open, not eligible, not enrolled, duplicate, no profile
- Application list and details access (students only see their own)
- Application status changes and cancelling
- Student profile create, edit, delete and student number rules
- Document upload, replace, delete and review, plus file type and size checks
- The eligibility matcher
- Form validation, login and registration flows

## Screenshots

Add screenshots to a `docs/screenshots/` folder and link them here, for example:

```markdown
![Student dashboard](docs/screenshots/student-dashboard.png)
```

## Team

- Backend: kylzie
- Frontend: ellamaedelarosa
