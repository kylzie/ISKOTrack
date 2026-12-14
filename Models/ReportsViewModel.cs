namespace ISKOTrack.Models;

public class ReportsViewModel
{
    public int TotalApplications { get; set; }

    public List<ApplicationStatusReport> Statuses { get; set; }
        = new();

    public List<ScholarshipApplicationReport> Scholarships { get; set; }
        = new();
}

public class ApplicationStatusReport
{
    public string Status { get; set; } = string.Empty;

    public int Count { get; set; }
}

public class ScholarshipApplicationReport
{
    public int ScholarshipId { get; set; }

    public string Title { get; set; } = string.Empty;

    public int Count { get; set; }
}