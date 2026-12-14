namespace ISKOTrack.Models;

public class StudentDashboardViewModel
{
    public StudentProfile? Profile { get; set; }

    public int ApplicationCount { get; set; }

    public int SavedCount { get; set; }

    public int UnreadCount { get; set; }

    public List<ScholarshipApplication> RecentApplications { get; set; }
        = new();

    public List<Announcement> RecentAnnouncements { get; set; }
        = new();
}