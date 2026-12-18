using ISKOTrack.Models;

namespace ISKOTrack.Services;

// Collects the numbers and lists shown on the admin and student dashboards.
public interface IDashboardService
{
    Task<AdminDashboardViewModel> BuildAdminAsync(string displayName, DateTime today);

    Task<StudentDashboardViewModel> BuildStudentAsync(
        string userId,
        string displayName,
        string? firstName,
        DateTime today);
}
