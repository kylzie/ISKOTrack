using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ISKOTrack.Controllers;

[Authorize]
public class AnnouncementsController : Controller
{
    private readonly IAnnouncementService _announcements;
    private readonly UserManager<ApplicationUser> _userManager;

    public AnnouncementsController(
        IAnnouncementService announcements,
        UserManager<ApplicationUser> userManager)
    {
        _announcements = announcements;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index()
    {
        return View(await _announcements.GetListAsync());
    }

    public async Task<IActionResult> Details(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var announcement = await _announcements.FindAsync(id.Value);

        if (announcement == null)
        {
            return NotFound();
        }

        return View(announcement);
    }

    public async Task<IActionResult> Image(int id)
    {
        var image = await _announcements.GetImageAsync(id);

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

        ModelState.Remove(nameof(Announcement.PostedByUserId));
        ModelState.Remove(nameof(Announcement.PostedAtUtc));

        if (!ModelState.IsValid)
        {
            return View(announcement);
        }

        var userId = _userManager.GetUserId(User)
            ?? throw new InvalidOperationException("Current user was not found.");

        await _announcements.CreateAsync(
            announcement,
            userId,
            newImage,
            id => Url.Action(nameof(Details), new { id }));

        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Edit(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var announcement = await _announcements.FindAsync(id.Value);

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

        if (!ModelState.IsValid)
        {
            // Show the saved picture state again on the form.
            announcement.ImageId = (await _announcements.FindAsync(id))?.ImageId;
            return View(announcement);
        }

        if (!await _announcements.UpdateAsync(id, announcement.Title, announcement.Body, newImage, removeImage))
        {
            return NotFound();
        }

        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var announcement = await _announcements.FindAsync(id.Value);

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
        if (!await _announcements.DeleteAsync(id))
        {
            return NotFound();
        }

        return RedirectToAction(nameof(Index));
    }
}
