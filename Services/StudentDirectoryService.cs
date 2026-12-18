using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Services;

public class StudentDirectoryService : IStudentDirectoryService
{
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
                    HasProfile = profile != null
                };
            })
            .ToList();
    }
}
