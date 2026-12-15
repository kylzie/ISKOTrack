using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Services;

public sealed class AccountLookup(ApplicationDbContext db, UserManager<ApplicationUser> users)
{
    public async Task<ApplicationUser?> FindAsync(string? identifier, string? accountType)
    {
        if (string.IsNullOrWhiteSpace(identifier) || identifier.Length > 256) return null;
        var value = identifier.Trim().ToUpperInvariant();
        var user = value.Contains('@')
            ? await users.FindByEmailAsync(value)
            : await db.StudentProfiles.Where(p => p.StudentNumber == value).Select(p => p.User).SingleOrDefaultAsync();
        if (user?.Email == null || !user.EmailConfirmed) return null;
        if (await users.IsInRoleAsync(user, "Admin")) return accountType == "Faculty" && value.Contains('@') ? user : null;
        return accountType == "Student" && EmailCodes.IsStudentEmail(user.Email) && await users.IsInRoleAsync(user, "Student") ? user : null;
    }
}
