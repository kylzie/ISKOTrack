namespace ISKOTrack.Models;

public class AdminDashboardViewModel
{
    public int OpenScholarships { get; set; }

    public int SubmittedApplications { get; set; }

    public int UnderReviewApplications { get; set; }

    public int ApprovedStudents { get; set; }

    public List<ScholarshipApplication> RecentApplications { get; set; }
        = new();
}