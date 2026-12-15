using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Services;

public sealed class AccountLookup(ApplicationDbContext db, UserManager<ApplicationUser> users,
    IWebHostEnvironment environment, ILogger<AccountLookup> logger)
{
    public async Task<ApplicationUser?> FindAsync(string? identifier, string? accountType)
    {
        if (string.IsNullOrWhiteSpace(identifier) || identifier.Length > 256) return null;
        var value = identifier.Trim().ToUpperInvariant();
        var user = value.Contains('@')
            ? await users.FindByEmailAsync(value)
            : await users.Users.SingleOrDefaultAsync(u => u.RegisteredStudentNumber == value)
                ?? await db.StudentProfiles.Where(p => p.StudentNumber == value)
                    .Select(p => p.User).SingleOrDefaultAsync();
        if (user?.Email == null) return Skip("ACCOUNT_NOT_FOUND");
        if (!user.EmailConfirmed) return Skip("EMAIL_UNCONFIRMED");
        if (await users.IsInRoleAsync(user, "Admin"))
            return accountType == "Faculty" && value.Contains('@') ? user : Skip("FACULTY_EMAIL_REQUIRED");
        if (accountType != "Student" || !await users.IsInRoleAsync(user, "Student"))
            return Skip("ROLE_MISMATCH");
        // Existing confirmed PUP accounts keep their original mailbox until securely changed.
        if (!EmailCodes.IsPersonalGmail(user.Email) && !EmailCodes.IsStudentEmail(user.Email))
            return Skip("STUDENT_DOMAIN_MISMATCH");
        return user;
    }

    private ApplicationUser? Skip(string reason)
    {
        if (environment.IsDevelopment()) logger.LogInformation("OTP: {Reason}", reason);
        return null;
    }
}
