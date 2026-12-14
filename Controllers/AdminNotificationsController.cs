using System.Security.Claims;
using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Controllers;

[Authorize(Roles = "Admin")]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AdminNotificationsController(ApplicationDbContext db) : Controller
{
    private string AdminId => User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("Admin identity not found.");

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        string adminId = AdminId;
        var applications = await db.Applications.AsNoTracking()
            .Include(a => a.Scholarship)
            .Include(a => a.StudentProfile).ThenInclude(p => p!.User)
            .OrderByDescending(a => a.SubmittedAtUtc)
            .ThenByDescending(a => a.ApplicationId)
            .Take(100)
            .ToListAsync();
        var readIds = await db.AdminApplicationReads.AsNoTracking()
            .Where(r => r.AdminUserId == adminId)
            .Select(r => r.ApplicationId)
            .ToListAsync();
        ViewBag.ReadIds = readIds.ToHashSet();
        return View(applications);
    }

    [HttpPost]
    public async Task<IActionResult> Open(int id)
    {
        string adminId = AdminId;
        if (!await db.Applications.AnyAsync(a => a.ApplicationId == id))
            return NotFound();
        if (!await db.AdminApplicationReads.AnyAsync(r => r.AdminUserId == adminId && r.ApplicationId == id))
        {
            db.AdminApplicationReads.Add(new AdminApplicationRead { AdminUserId = adminId, ApplicationId = id });
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
                if (!await db.AdminApplicationReads.AnyAsync(r => r.AdminUserId == adminId && r.ApplicationId == id))
                    throw;
            }
        }
        return RedirectToAction("Details", "Applications", new { id });
    }
}
