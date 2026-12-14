using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Controllers;

[Authorize(Roles = "Admin")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
public class ReportsController : Controller
{
    private readonly ApplicationDbContext _context;

    public ReportsController(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index()
    {
        var statuses = await _context.Applications
            .AsNoTracking()
            .GroupBy(application => application.Status)
            .Select(group => new ApplicationStatusReport
            {
                Status = group.Key,
                Count = group.Count()
            })
            .OrderBy(item => item.Status)
            .ToListAsync();

        var scholarships = await _context.Scholarships
            .AsNoTracking()
            .Select(scholarship => new ScholarshipApplicationReport
            {
                ScholarshipId = scholarship.ScholarshipId,

                Title = scholarship.Title,

                Count = _context.Applications.Count(application =>
                    application.ScholarshipId ==
                    scholarship.ScholarshipId)
            })
            .OrderBy(item => item.Title)
            .ThenBy(item => item.ScholarshipId)
            .ToListAsync();

        var model = new ReportsViewModel
        {
            TotalApplications =
                statuses.Sum(item => item.Count),

            Statuses = statuses,

            Scholarships = scholarships
        };

        return View(model);
    }
}