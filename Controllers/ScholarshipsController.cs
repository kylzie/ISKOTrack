using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ISKOTrack.Controllers;

public class ScholarshipsController : Controller
{
    private readonly IScholarshipService _scholarships;
    private readonly UserManager<ApplicationUser> _userManager;

    public ScholarshipsController(
        IScholarshipService scholarships,
        UserManager<ApplicationUser> userManager)
    {
        _scholarships = scholarships;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index()
    {
        var scholarships = await _scholarships.GetListAsync(
            includeUnpublished: User.IsInRole("Admin"));

        var userId = _userManager.GetUserId(User);

        ViewBag.SavedScholarshipIds = User.IsInRole("Student") && userId != null
            ? await _scholarships.GetSavedIdsAsync(userId)
            : new HashSet<int>();

        return View(scholarships);
    }

    public async Task<IActionResult> Details(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var scholarship = await _scholarships.FindAsync(id.Value);

        if (scholarship == null)
        {
            return NotFound();
        }

        var userId = _userManager.GetUserId(User);

        // Unpublished scholarships are visible to admins and to students who already applied.
        if (!scholarship.IsPublished && !User.IsInRole("Admin"))
        {
            var applied = userId != null &&
                await _scholarships.HasAppliedAsync(scholarship.ScholarshipId, userId);

            if (!applied)
            {
                return NotFound();
            }
        }

        ViewBag.IsSaved = User.IsInRole("Student") && userId != null &&
            await _scholarships.IsSavedAsync(scholarship.ScholarshipId, userId);

        return View(scholarship);
    }

    public async Task<IActionResult> Image(int id)
    {
        var scholarship = await _scholarships.FindAsync(id);

        if (scholarship == null || (!scholarship.IsPublished && !User.IsInRole("Admin")))
        {
            return NotFound();
        }

        var image = await _scholarships.GetImageAsync(id);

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

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Create(
        [Bind("Title,Provider,Description,AwardAmount,OpensAtUtc,Deadline,PublicationStatus")]
        Scholarship scholarship,
        IFormFile? image)
    {
        var (newImage, imageError) = await ImageUpload.ReadAsync(image);

        if (imageError != null)
        {
            ModelState.AddModelError("image", imageError);
        }

        if (!ModelState.IsValid)
        {
            return View(scholarship);
        }

        await _scholarships.CreateAsync(scholarship, newImage);

        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Edit(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var scholarship = await _scholarships.FindAsync(id.Value);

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
            "ScholarshipId,Title,Provider,Description,AwardAmount,OpensAtUtc,Deadline,PublicationStatus")]
        Scholarship scholarship,
        IFormFile? image,
        bool removeImage)
    {
        if (id != scholarship.ScholarshipId)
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
            scholarship.ImageId = (await _scholarships.FindAsync(id))?.ImageId;
            return View(scholarship);
        }

        if (!await _scholarships.UpdateAsync(id, scholarship, newImage, removeImage))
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

        var scholarship = await _scholarships.FindAsync(id.Value);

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
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        switch (await _scholarships.DeleteAsync(id))
        {
            case DeleteOutcome.NotFound:
                return NotFound();

            case DeleteOutcome.HasApplications:
                TempData["Error"] =
                    "This scholarship already has applications, so it cannot be deleted. Set it to Inactive instead.";
                return RedirectToAction(nameof(Edit), new { id });

            default:
                return RedirectToAction(nameof(Index));
        }
    }
}
