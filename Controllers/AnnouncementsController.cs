using ISKOTrack.Data;
using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Controllers;

[Authorize]
public class AnnouncementsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;

    public AnnouncementsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index()
    {
        var announcements = await _context.Announcements
            .AsNoTracking()
            .Include(item => item.PostedByUser)
            .OrderByDescending(item => item.PostedAtUtc)
            .ToListAsync();

        return View(announcements);
    }

    public async Task<IActionResult> Details(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var announcement = await _context.Announcements
            .AsNoTracking()
            .Include(item => item.PostedByUser)
            .FirstOrDefaultAsync(item =>
                item.AnnouncementId == id);

        if (announcement == null)
        {
            return NotFound();
        }

        return View(announcement);
    }

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Photo(int id)
    {
        var post = await _context.Announcements.AsNoTracking()
            .SingleOrDefaultAsync(p => p.AnnouncementId == id);
        if (post == null) return NotFound();
        return await this.ServeAsync(_context, post.ImageId);
    }

    [Authorize(Roles = "Admin")]
    public IActionResult Create()
    {
        return View();
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        [Bind("Title,Body")] Announcement announcement, IFormFile? image = null)
    {
        announcement.PostedByUserId =
            _userManager.GetUserId(User)
            ?? throw new InvalidOperationException(
                "Current user was not found.");

        announcement.PostedAtUtc = DateTime.UtcNow;

        ModelState.Remove(nameof(Announcement.PostedByUserId));
        ModelState.Remove(nameof(Announcement.PostedAtUtc));

        var photo = await PostImages.ReadAsync(image, false, ModelState);
        if (!ModelState.IsValid)
        {
            return View(announcement);
        }

        announcement.ImageId = _context.ReplaceImage(null, photo);
        _context.Announcements.Add(announcement);
        await _context.QueueAnnouncementAsync(announcement);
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

        var announcement = await _context.Announcements
            .FindAsync(id);

        if (announcement == null)
        {
            return NotFound();
        }

        return View(announcement);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(
        int id,
        [Bind("AnnouncementId,Title,Body")]
        Announcement announcement, IFormFile? image = null, bool removeImage = false)
    {
        if (id != announcement.AnnouncementId)
        {
            return NotFound();
        }

        var existingAnnouncement =
            await _context.Announcements.FindAsync(id);

        if (existingAnnouncement == null)
        {
            return NotFound();
        }

        var photo = await PostImages.ReadAsync(image, removeImage, ModelState);
        if (!ModelState.IsValid)
        {
            announcement.ImageId = existingAnnouncement.ImageId;
            return View(announcement);
        }
        if (removeImage || photo != null)
            existingAnnouncement.ImageId = _context.ReplaceImage(existingAnnouncement.ImageId, photo);

        existingAnnouncement.Title = announcement.Title;
        existingAnnouncement.Body = announcement.Body;
        var notices = await _context.Notifications
            .Where(n => n.AnnouncementId == id).ToListAsync();
        foreach (var notice in notices) notice.Message = announcement.Title;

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

        var announcement = await _context.Announcements
            .FindAsync(id);

        if (announcement == null)
        {
            return NotFound();
        }

        return View(announcement);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var announcement = await _context.Announcements
            .FindAsync(id);

        if (announcement == null)
        {
            return NotFound();
        }

        _context.ReplaceImage(announcement.ImageId, null);
        _context.Announcements.Remove(announcement);
        await _context.SaveChangesAsync();

        return RedirectToAction(nameof(Index));
    }
}
