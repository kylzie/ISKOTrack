using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ISKOTrack.Controllers;

[Authorize(Roles = "Student")]
public class SavedScholarshipsController : Controller
{
    private readonly ISavedScholarshipService _saved;
    private readonly UserManager<ApplicationUser> _userManager;

    public SavedScholarshipsController(
        ISavedScholarshipService saved,
        UserManager<ApplicationUser> userManager)
    {
        _saved = saved;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index()
    {
        return View(await _saved.GetListAsync(CurrentUserId()));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(
        int scholarshipId,
        string? returnUrl)
    {
        if (!await _saved.SaveAsync(CurrentUserId(), scholarshipId))
        {
            return NotFound();
        }

        return RedirectBack(returnUrl, scholarshipId);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Unsave(
        int scholarshipId,
        string? returnUrl)
    {
        await _saved.UnsaveAsync(CurrentUserId(), scholarshipId);

        return RedirectBack(returnUrl, scholarshipId);
    }

    private string CurrentUserId()
    {
        return _userManager.GetUserId(User)
            ?? throw new InvalidOperationException(
                "Current user was not found.");
    }

    private IActionResult RedirectBack(
        string? returnUrl,
        int scholarshipId)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) &&
            Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction(
            "Details",
            "Scholarships",
            new
            {
                id = scholarshipId
            })!;
    }
}