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
    private readonly NotificationService _notifications;

    public AnnouncementsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        NotificationService notifications)
    {
        _context = context;
        _userManager = userManager;
        _notifications = notifications;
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

    public async Task<IActionResult> Image(int id)
    {
        var image = await _context.Announcements
            .AsNoTracking()
            .Where(item => item.AnnouncementId == id && item.ImageId != null)
            .Select(item => item.Image)
            .FirstOrDefaultAsync();

        if (image == null)
        {
            return NotFound();
        }

        return File(image.Data, image.ContentType);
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
        [Bind("Title,Body")] Announcement announcement,
        IFormFile? image)
    {
        var (newImage, imageError) = await ImageUpload.ReadAsync(image);

        if (imageError != null)
        {
            ModelState.AddModelError("image", imageError);
        }

        announcement.PostedByUserId =
            _userManager.GetUserId(User)
            ?? throw new InvalidOperationException(
                "Current user was not found.");

        announcement.PostedAtUtc = DateTime.UtcNow;

        ModelState.Remove(nameof(Announcement.PostedByUserId));
        ModelState.Remove(nameof(Announcement.PostedAtUtc));

        if (!ModelState.IsValid)
        {
            return View(announcement);
        }

        if (newImage != null)
        {
            announcement.Image = new StoredImage
            {
                ContentType = newImage.ContentType,
                Data = newImage.Data
            };
        }

        _context.Announcements.Add(announcement);
        await _context.SaveChangesAsync();

        await _notifications.AddForAllStudentsAsync(
            NotificationKinds.Announcement,
            "New announcement",
            announcement.Title,
            Url.Action(
                nameof(Details),
                new { id = announcement.AnnouncementId }));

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
        Announcement announcement,
        IFormFile? image,
        bool removeImage)
    {
        if (id != announcement.AnnouncementId)
        {
            return NotFound();
        }

        var (newImage, imageError) = await ImageUpload.ReadAsync(image);

        if (imageError != null)
        {
            ModelState.AddModelError("image", imageError);
        }

        var existingAnnouncement = await _context.Announcements
            .Include(item => item.Image)
            .FirstOrDefaultAsync(item => item.AnnouncementId == id);

        if (existingAnnouncement == null)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            // Show the saved picture state again on the form.
            announcement.ImageId = existingAnnouncement.ImageId;
            return View(announcement);
        }

        existingAnnouncement.Title = announcement.Title;
        existingAnnouncement.Body = announcement.Body;

        if (newImage != null || removeImage)
        {
            if (existingAnnouncement.Image != null)
            {
                _context.StoredImages.Remove(existingAnnouncement.Image);
                existingAnnouncement.Image = null;
            }

            if (newImage != null)
            {
                existingAnnouncement.Image = new StoredImage
                {
                    ContentType = newImage.ContentType,
                    Data = newImage.Data
                };
            }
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
            .Include(item => item.Image)
            .FirstOrDefaultAsync(item => item.AnnouncementId == id);

        if (announcement == null)
        {
            return NotFound();
        }

        if (announcement.Image != null)
        {
            _context.StoredImages.Remove(announcement.Image);
        }

        _context.Announcements.Remove(announcement);
        await _context.SaveChangesAsync();

        return RedirectToAction(nameof(Index));
    }
}