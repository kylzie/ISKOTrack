using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Services;

public class StudentDirectoryService : IStudentDirectoryService
{
    private static readonly string[] EnrollmentStatuses = { "Enrolled", "LOA", "Not Enrolled" };

    private readonly ApplicationDbContext _context;

    public StudentDirectoryService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<List<StudentRowViewModel>> GetRowsAsync()
    {
        var students = await (
            from userRole in _context.UserRoles
            join role in _context.Roles on userRole.RoleId equals role.Id
            join user in _context.Users on userRole.UserId equals user.Id
            where role.Name == "Student"
            select user)
            .AsNoTracking()
            .ToListAsync();

        var profiles = await _context.StudentProfiles.AsNoTracking().ToListAsync();

        return students
            .OrderBy(student => student.LastName)
            .ThenBy(student => student.FirstName)
            .Select(student =>
            {
                var profile = profiles.FirstOrDefault(item => item.UserId == student.Id);

                return new StudentRowViewModel
                {
                    Name = student.DisplayName(),
                    Email = student.Email ?? string.Empty,
                    StudentNumber = profile?.StudentNumber ?? student.StudentNumber(),
                    Program = profile?.Program,
                    YearLevel = profile?.YearLevel,
                    Gwa = profile?.Gwa,
                    HasProfile = profile != null,
                    StudentProfileId = profile?.StudentProfileId,
                    UserId = student.Id,
                    VerificationStatus = student.VerificationStatus,
                    EnrollmentStatus = profile?.EnrollmentStatus ?? "Not Enrolled",
                    EnrolledSchoolYear = profile?.EnrolledSchoolYear,
                    EnrolledSemester = profile?.EnrolledSemester
                };
            })
            .ToList();
    }

    public async Task<bool> SetVerificationAsync(string userId, string status)
    {
        if (!StudentVerification.IsValid(status)) return false;
        var user = await _context.Users.FirstOrDefaultAsync(item => item.Id == userId);
        if (user == null) return false;
        var changed = user.VerificationStatus != status;
        user.VerificationStatus = status;
        user.VerifiedAtUtc = status == StudentVerification.Verified ? DateTime.UtcNow : null;
        if (changed && status != StudentVerification.Pending)
        {
            _context.Notifications.Add(new Notification
            {
                UserId = userId,
                Kind = NotificationKinds.Application,
                Title = status == StudentVerification.Verified ? "Your enrollment was verified" : "Your enrollment was not verified",
                Message = status == StudentVerification.Verified
                    ? "An admin confirmed your enrollment. You can now apply for scholarships."
                    : "An admin could not confirm your enrollment. Please contact the scholarship office.",
                CreatedAtUtc = DateTime.UtcNow
            });
        }
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<string?> UpdateEnrollmentAsync(int studentProfileId, string status, string? schoolYear, string? semester)
    {
        if (!EnrollmentStatuses.Contains(status)) return "Choose a valid enrollment status.";
        var profile = await _context.StudentProfiles.FirstOrDefaultAsync(item => item.StudentProfileId == studentProfileId);
        if (profile == null) return "That student profile was not found.";
        var needsTerm = status is "Enrolled" or "LOA";
        if (needsTerm && (string.IsNullOrWhiteSpace(schoolYear) || string.IsNullOrWhiteSpace(semester)))
            return "Choose a school year and semester.";
        profile.EnrollmentStatus = status;
        profile.EnrolledSchoolYear = needsTerm ? schoolYear!.Trim() : null;
        profile.EnrolledSemester = needsTerm ? semester!.Trim() : null;
        await _context.SaveChangesAsync();
        return null;
    }
}
