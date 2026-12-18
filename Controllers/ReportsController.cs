using System.Globalization;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISKOTrack.Controllers;

[Authorize(Roles = "Admin")]
public class ReportsController : Controller
{
    private readonly IReportService _reports;

    public ReportsController(IReportService reports)
    {
        _reports = reports;
    }

    public async Task<IActionResult> Index(
        DateTime? from,
        DateTime? to,
        int? scholarshipId)
    {
        return View(await _reports.BuildAsync(from, to, scholarshipId));
    }

    // format = "csv" (default) or "xlsx" (Excel)
    public async Task<IActionResult> Export(
        DateTime? from,
        DateTime? to,
        int? scholarshipId,
        string format = "csv")
    {
        var table = await _reports.ExportApplicationsAsync(from, to, scholarshipId);

        var name = "iskotrack-applications-"
            + DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

        return string.Equals(format, "xlsx", StringComparison.OrdinalIgnoreCase)
            ? File(ExportWriter.ToXlsx(table), ExportWriter.XlsxType, name + ".xlsx")
            : File(ExportWriter.ToCsv(table), ExportWriter.CsvType, name + ".csv");
    }
}
