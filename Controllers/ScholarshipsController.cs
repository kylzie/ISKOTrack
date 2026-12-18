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
    private readonly IScholarshipAlertService _alerts;

    public ScholarshipsController(
        IScholarshipService scholarships,
        UserManager<ApplicationUser> userManager,
        IScholarshipAlertService alerts)
    {
        _scholarships = scholarships;
        _userManager = userManager;
        _alerts = alerts;
    }

    private string BaseUrl() => $"{Request.Scheme}://{Request.Host}";

    public async Task<IActionResult> Index(
        string? college,
        decimal? minAmount,
        int? closing,
        bool openOnly,
        string? sort)
    {
        var filter = new ScholarshipFilter(
            string.IsNullOrWhiteSpace(college) ? null : college,
            minAmount,
            closing is > 0 and <= 365 ? closing : null,
            openOnly,
            sort is "amount" or "title" ? sort : null);

        var scholarships = await _scholarships.GetListAsync(
            includeUnpublished: User.IsInRole("Admin"),
            filter: filter);

        ViewBag.Filter = filter;

        ViewBag.Matches = User.IsInRole("Student")
            ? await _scholarships.GetMatchesAsync(
                _userManager.GetUserId(User),
                scholarships.Select(item => item.ScholarshipId))
            : new StudentMatches();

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

        // Students whose profile matches hear about a new open scholarship.
        if (scholarship.IsPublished)
        {
            await _alerts.NotifyMatchingStudentsAsync(scholarship.ScholarshipId, BaseUrl());
        }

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

        var wasPublished = (await _scholarships.FindAsync(id))?.IsPublished ?? false;

        if (!await _scholarships.UpdateAsync(id, scholarship, newImage, removeImage))
        {
            return NotFound();
        }

        // Publishing a draft is the moment matching students are told.
        if (!wasPublished && scholarship.IsPublished)
        {
            await _alerts.NotifyMatchingStudentsAsync(id, BaseUrl());
        }

        return RedirectToAction(nameof(Index));
    }

    // Admin button: send deadline reminders now instead of waiting for the daily check.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SendReminders([FromServices] IConfiguration configuration)
    {
        var sent = await _alerts.SendDeadlineRemindersAsync(
            DateTime.Today,
            configuration.GetValue("Reminders:DaysBefore", 3),
            BaseUrl());

        TempData["Success"] = sent == 0
            ? "No new reminders were needed. Students are only reminded once per scholarship."
            : $"Sent {sent} deadline reminder(s) in the app and by email.";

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
