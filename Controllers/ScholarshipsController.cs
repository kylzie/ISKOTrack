using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Controllers;

public class ScholarshipsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;

    public ScholarshipsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index()
    {
        var query = _context.Scholarships.AsNoTracking();
        if (!User.IsInRole("Admin"))
            query = query.Where(item => item.PublicationStatus == "Active");

        var scholarships = await query
            .OrderBy(item => item.Deadline)
            .ToListAsync();

        if (User.IsInRole("Student"))
        {
            var userId = _userManager.GetUserId(User);

            if (userId != null)
            {
                var savedIds = await _context.SavedScholarships
                    .Where(saved =>
                        saved.UserId == userId)
                    .Select(saved =>
                        saved.ScholarshipId)
                    .ToListAsync();

                ViewBag.SavedScholarshipIds =
                    savedIds.ToHashSet();
            }
            else
            {
                ViewBag.SavedScholarshipIds =
                    new HashSet<int>();
            }
        }
        else
        {
            ViewBag.SavedScholarshipIds =
                new HashSet<int>();
        }

        return View(scholarships);
    }

    public async Task<IActionResult> Details(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var scholarship = await _context.Scholarships
            .AsNoTracking()
            .FirstOrDefaultAsync(item =>
                item.ScholarshipId == id);

        if (scholarship == null)
        {
            return NotFound();
        }

        if (scholarship.PublicationStatus != "Active" && !User.IsInRole("Admin"))
        {
            var userId = _userManager.GetUserId(User);
            var hasHistory = userId != null && (
                await _context.SavedScholarships.AnyAsync(s => s.UserId == userId && s.ScholarshipId == id) ||
                await _context.Applications.AnyAsync(a => a.StudentProfile!.UserId == userId && a.ScholarshipId == id));
            if (!hasHistory) return NotFound();
        }

        if (User.IsInRole("Student"))
        {
            var userId = _userManager.GetUserId(User);

            ViewBag.AlreadyApplied = userId != null &&
                await _context.Applications.AnyAsync(a =>
                    a.ScholarshipId == scholarship.ScholarshipId &&
                    a.StudentProfile!.UserId == userId);

            ViewBag.IsSaved =
                userId != null &&
                await _context.SavedScholarships
                    .AnyAsync(saved =>
                        saved.UserId == userId &&
                        saved.ScholarshipId ==
                            scholarship.ScholarshipId);
        }
        else
        {
            ViewBag.IsSaved = false;
        }

        return View(scholarship);
    }

    [Authorize(Roles = "Admin")]
    public IActionResult Create()
    {
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Create(
        [Bind("Title,Provider,Description,Deadline,PublicationStatus")]
        Scholarship scholarship)
    {
        if (!ModelState.IsValid)
        {
            return View(scholarship);
        }

        _context.Scholarships.Add(scholarship);
        await _context.SaveChangesAsync();

        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Edit(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var scholarship = await _context.Scholarships
            .FirstOrDefaultAsync(item =>
                item.ScholarshipId == id);

        if (scholarship == null)
        {
            return NotFound();
        }

        return View(scholarship);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Edit(
        int id,
        [Bind(
            "ScholarshipId,Title,Provider,Description,Deadline,PublicationStatus")]
        Scholarship scholarship)
    {
        if (id != scholarship.ScholarshipId)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            return View(scholarship);
        }

        var existingScholarship =
            await _context.Scholarships
                .FirstOrDefaultAsync(item =>
                    item.ScholarshipId == id);

        if (existingScholarship == null)
        {
            return NotFound();
        }

        var previousStatus = existingScholarship.PublicationStatus;
        existingScholarship.Title =
            scholarship.Title;

        existingScholarship.Provider =
            scholarship.Provider;

        existingScholarship.Description =
            scholarship.Description;

        existingScholarship.Deadline =
            scholarship.Deadline;

        existingScholarship.PublicationStatus = scholarship.PublicationStatus;

        if (previousStatus == "Active" && scholarship.PublicationStatus != "Active")
        {
            var profiles = await _context.StudentProfiles
                .Where(p => _context.SavedScholarships.Any(s =>
                        s.UserId == p.UserId && s.ScholarshipId == id) ||
                    _context.Applications.Any(a =>
                        a.StudentProfileId == p.StudentProfileId && a.ScholarshipId == id))
                .Where(p => !_context.NotificationPreferences.Any(o =>
                    o.StudentProfileId == p.StudentProfileId && !o.Availability))
                .Select(p => p.StudentProfileId)
                .ToListAsync();
            foreach (var profileId in profiles)
                _context.Notifications.Add(new Notification
                {
                    StudentProfileId = profileId,
                    Kind = NoticeKind.Availability,
                    ScholarshipId = id,
                    Message = $"{scholarship.Title} is no longer accepting new applications."
                });
        }

        await _context.SaveChangesAsync();

        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var scholarship = await _context.Scholarships
            .AsNoTracking()
            .FirstOrDefaultAsync(item =>
                item.ScholarshipId == id);

        if (scholarship == null)
        {
            return NotFound();
        }

        return View(scholarship);
    }

    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteConfirmed(
        int id)
    {
        var scholarship =
            await _context.Scholarships
                .FirstOrDefaultAsync(item =>
                    item.ScholarshipId == id);

        if (scholarship == null)
        {
            return NotFound();
        }

        _context.Scholarships.Remove(scholarship);
        await _context.SaveChangesAsync();

        return RedirectToAction(nameof(Index));
    }
}
