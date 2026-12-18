using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Services;

public class DashboardService : IDashboardService
{
    private readonly ApplicationDbContext _context;

    public DashboardService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<AdminDashboardViewModel> BuildAdminAsync(string displayName, DateTime today)
    {
        var (scholarships, open, closingSoon) = await LoadScholarshipsAsync(today);

        var studentCount = await (
            from userRole in _context.UserRoles
            join role in _context.Roles on userRole.RoleId equals role.Id
            where role.Name == "Student"
            select userRole.UserId)
            .Distinct()
            .CountAsync();

        var allApplications = await _context.Applications
            .AsNoTracking()
            .Include(item => item.Scholarship)
            .Include(item => item.StudentProfile)
                .ThenInclude(item => item!.User)
            .ToListAsync();

        var awaiting = allApplications
            .Where(item => IsPending(item.Status))
            .OrderBy(item => item.SubmittedAtUtc)
            .ToList();

        return new AdminDashboardViewModel
        {
            DisplayName = displayName,
            TotalScholarships = scholarships.Count,
            OpenCount = open.Count,
            ClosingSoonCount = closingSoon.Count,
            ClosedCount = scholarships.Count - open.Count,
            StudentCount = studentCount,
            ProfileCount = await _context.StudentProfiles.CountAsync(),
            PendingVerificationCount = await _context.Users.CountAsync(u => u.VerificationStatus == StudentVerification.Pending),
            PendingApplications = allApplications.Count(item => item.Status == ApplicationStatuses.Submitted),
            TotalApplications = allApplications.Count,
            ApprovedApplications = allApplications.Count(item => item.Status == ApplicationStatuses.Approved),
            ApprovedScholars = allApplications
                .Where(item => item.Status == ApplicationStatuses.Approved)
                .Select(item => item.StudentProfileId)
                .Distinct()
                .Count(),
            ReviewQueue = awaiting.Take(5).ToList(),
            LatestAnnouncements = await LatestAnnouncementsAsync(),
            AnnouncementCount = await _context.Announcements.CountAsync(),
            NeedsAttention = closingSoon.Take(5).ToList(),
            Upcoming = open.Take(5).ToList()
        };
    }

    public async Task<StudentDashboardViewModel> BuildStudentAsync(
        string userId,
        string displayName,
        string? firstName,
        DateTime today)
    {
        var (scholarships, open, closingSoon) = await LoadScholarshipsAsync(today);

        var profile = await _context.StudentProfiles
            .AsNoTracking()
            .Include(item => item.User)
            .FirstOrDefaultAsync(item => item.UserId == userId);

        var myApplications = await _context.Applications
            .AsNoTracking()
            .Include(item => item.Scholarship)
            .Where(item => item.StudentProfile!.UserId == userId)
            .OrderByDescending(item => item.SubmittedAtUtc)
            .ToListAsync();

        var matches = await EligibilityMatcher.LoadAsync(
            _context,
            userId,
            open.Select(item => item.ScholarshipId));

        var savedCount = await _context.SavedScholarships
            .CountAsync(item =>
                item.UserId == userId &&
                item.Scholarship!.PublicationStatus == PublicationStatuses.Active);

        return new StudentDashboardViewModel
        {
            DisplayName = displayName,
            FirstName = string.IsNullOrWhiteSpace(firstName) ? displayName : firstName.Trim(),
            Profile = profile,
            VerificationStatus = await _context.Users.Where(u => u.Id == userId)
                .Select(u => u.VerificationStatus).FirstOrDefaultAsync() ?? StudentVerification.Verified,
            OpenCount = open.Count,
            ClosingSoonCount = closingSoon.Count,
            ClosedCount = scholarships.Count - open.Count,
            Deadlines = open.Take(4).ToList(),
            Available = open.OrderByDescending(item => item.ScholarshipId).Take(4).ToList(),
            ActiveApplications = myApplications.Count(item => IsPending(item.Status)),
            ApprovedApplications = myApplications.Count(item => item.Status == ApplicationStatuses.Approved),
            RecentApplications = myApplications.Take(5).ToList(),
            SavedCount = savedCount,
            Matches = matches,
            EligibleCount = matches.ByScholarship.Values.Count(item => item.Level == MatchLevel.Eligible),
            PartialCount = matches.ByScholarship.Values.Count(item => item.Level == MatchLevel.Partial),
            Announcements = await LatestAnnouncementsAsync()
        };
    }

    private async Task<(List<Scholarship> All, List<Scholarship> Open, List<Scholarship> ClosingSoon)>
        LoadScholarshipsAsync(DateTime today)
    {
        var all = await _context.Scholarships
            .AsNoTracking()
            .Where(item => item.PublicationStatus == PublicationStatuses.Active)
            .OrderBy(item => item.Deadline)
            .ToListAsync();

        var open = all.Where(item => item.IsAcceptingApplications(today)).ToList();

        var closingSoon = open.Where(item => (item.Deadline.Date - today).Days <= 7).ToList();

        return (all, open, closingSoon);
    }

    private Task<List<Announcement>> LatestAnnouncementsAsync()
    {
        return _context.Announcements
            .AsNoTracking()
            .OrderByDescending(item => item.PostedAtUtc)
            .Take(3)
            .ToListAsync();
    }

    private static bool IsPending(string status)
    {
        return status == ApplicationStatuses.Submitted
            || status == ApplicationStatuses.UnderReview;
    }
}
