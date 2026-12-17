using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Services;

public class StudentProfileService : IStudentProfileService
{
    private readonly ApplicationDbContext _context;

    public StudentProfileService(ApplicationDbContext context)
    {
        _context = context;
    }

    public Task<List<StudentProfile>> GetForUserAsync(string userId)
    {
        return _context.StudentProfiles
            .Where(profile => profile.UserId == userId)
            .ToListAsync();
    }

    public Task<StudentProfile?> FindOwnedAsync(int profileId, string userId)
    {
        return _context.StudentProfiles
            .FirstOrDefaultAsync(item =>
                item.StudentProfileId == profileId &&
                item.UserId == userId);
    }

    public Task<bool> HasProfileAsync(string userId)
    {
        return _context.StudentProfiles.AnyAsync(item => item.UserId == userId);
    }

    public Task<string?> GetRegisteredNumberAsync(string userId)
    {
        return _context.Users
            .Where(user => user.Id == userId)
            .Select(user => user.RegisteredStudentNumber)
            .FirstOrDefaultAsync();
    }

    public async Task<bool> IsNumberTakenAsync(string studentNumber, string userId, int? exceptProfileId = null)
    {
        var reservedByOtherAccount = await _context.Users.AnyAsync(user =>
            user.Id != userId &&
            user.RegisteredStudentNumber == studentNumber);

        if (reservedByOtherAccount)
        {
            return true;
        }

        return await _context.StudentProfiles.AnyAsync(item =>
            item.StudentNumber == studentNumber &&
            item.StudentProfileId != exceptProfileId);
    }

    public async Task CreateAsync(StudentProfile profile, string userId)
    {
        profile.UserId = userId;

        await ReserveNumberAsync(userId, profile.StudentNumber);
        _context.StudentProfiles.Add(profile);
        await _context.SaveChangesAsync();

        // The member ID uses the database ID, so it is set after the first save.
        profile.MemberId = $"STU-{DateTime.UtcNow:yyyy}-{profile.StudentProfileId:D6}";

        await _context.SaveChangesAsync();
    }

    public async Task<bool> UpdateAsync(int profileId, string userId, StudentProfile values)
    {
        var existing = await FindOwnedAsync(profileId, userId);

        if (existing == null)
        {
            return false;
        }

        await ReserveNumberAsync(userId, values.StudentNumber);

        existing.StudentNumber = values.StudentNumber;
        existing.Campus = values.Campus;
        existing.College = values.College;
        existing.Program = values.Program;
        existing.YearLevel = values.YearLevel;
        existing.Gwa = values.Gwa;
        existing.IncomeBracket = values.IncomeBracket;
        existing.EnrollmentStatus = values.EnrollmentStatus;
        existing.EnrolledSchoolYear = values.EnrolledSchoolYear;
        existing.EnrolledSemester = values.EnrolledSemester;

        await _context.SaveChangesAsync();

        return true;
    }

    public async Task<DeleteOutcome> DeleteAsync(int profileId, string userId)
    {
        var profile = await FindOwnedAsync(profileId, userId);

        if (profile == null)
        {
            return DeleteOutcome.NotFound;
        }

        // Applications keep a link to the profile, so it cannot be deleted while any exist.
        var hasApplications = await _context.Applications
            .AnyAsync(application => application.StudentProfileId == profile.StudentProfileId);

        if (hasApplications)
        {
            return DeleteOutcome.HasApplications;
        }

        _context.StudentProfiles.Remove(profile);
        await _context.SaveChangesAsync();

        return DeleteOutcome.Deleted;
    }

    // The first student number saved is kept on the account so no one else can use it.
    private async Task ReserveNumberAsync(string userId, string studentNumber)
    {
        var account = await _context.Users.SingleAsync(user => user.Id == userId);
        account.RegisteredStudentNumber ??= studentNumber;
    }
}
