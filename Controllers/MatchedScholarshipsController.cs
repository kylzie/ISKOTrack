using System.Globalization;
using ISKOTrack.Data;
using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Controllers;

[Authorize(Roles = "Student")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
public class MatchedScholarshipsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;

    public MatchedScholarshipsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index()
    {
        var userId = _userManager.GetUserId(User);

        if (userId == null)
        {
            return Challenge();
        }

        var profile = await _context.StudentProfiles
            .AsNoTracking()
            .SingleOrDefaultAsync(p => p.UserId == userId);

        ViewBag.IsMatched = true;

        ViewBag.SavedScholarshipIds =
            (await _context.SavedScholarships
                .AsNoTracking()
                .Where(s => s.UserId == userId)
                .Select(s => s.ScholarshipId)
                .ToListAsync())
            .ToHashSet();

        if (profile == null)
        {
            ViewBag.ProfileMissing = true;

            return View(
                "~/Views/Scholarships/Index.cshtml",
                new List<Scholarship>());
        }

        var today = ScholarshipReminders.PhilippineDate(
            DateTimeOffset.UtcNow);

        var available = await _context.Scholarships
            .AsNoTracking()
            .Include(s => s.EligibilityCriteria)
            .Where(s =>
                s.PublicationStatus == "Active" &&
                s.Deadline >= today)
            .OrderBy(s => s.Deadline)
            .ThenBy(s => s.ScholarshipId)
            .ToListAsync();

        var matched = available
            .Where(s => s.EligibilityCriteria
                .All(rule => Matches(profile, rule)))
            .ToList();

        return View(
            "~/Views/Scholarships/Index.cshtml",
            matched);
    }

    private static bool Matches(
        StudentProfile profile,
        EligibilityCriterion rule)
    {
        if (rule.Field is "College" or "IncomeBracket")
        {
            var value = rule.Field == "College"
                ? profile.College
                : profile.IncomeBracket;

            return rule.Operator == "=" &&
                string.Equals(
                    value.Trim(),
                    rule.RequiredValue.Trim(),
                    StringComparison.OrdinalIgnoreCase);
        }

        if (rule.Field is not ("Gwa" or "YearLevel") ||
            !decimal.TryParse(
                rule.RequiredValue,
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out var target))
        {
            return false;
        }

        var actual = rule.Field == "Gwa"
            ? profile.Gwa
            : profile.YearLevel;

        return rule.Operator switch
        {
            "<=" => actual <= target,
            ">=" => actual >= target,
            "=" => actual == target,
            _ => false
        };
    }
}
