using ISKOTrack.Models;

namespace ISKOTrack.Services;

// A simple table of text for export to CSV or Excel.
public class ExportTable
{
    public ExportTable(IEnumerable<string> headers)
    {
        Headers = headers.ToList();
    }

    public List<string> Headers { get; }

    public List<string[]> Rows { get; } = new();
}

// Builds the admin report numbers and the application export, so the controller only
// handles the request and the file download.
public interface IReportService
{
    Task<ReportViewModel> BuildAsync(DateTime? from, DateTime? to, int? scholarshipId);

    Task<ExportTable> ExportApplicationsAsync(DateTime? from, DateTime? to, int? scholarshipId);
}
