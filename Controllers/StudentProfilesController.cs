using System.Linq;
using System.Threading.Tasks;
using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ISKOTrack.Controllers
{
    [Authorize(Roles = "Student")]
    public class StudentProfilesController : Controller
    {
        private readonly IStudentProfileService _profiles;
        private readonly UserManager<ApplicationUser> _userManager;

        private static readonly string[] AllowedEnrollmentStatuses =
            { "Enrolled", "LOA", "Not Enrolled" };

        public StudentProfilesController(
            IStudentProfileService profiles,
            UserManager<ApplicationUser> userManager)
        {
            _profiles = profiles;
            _userManager = userManager;
        }

        private string CurrentUserId()
        {
            return _userManager.GetUserId(User)
                ?? throw new System.InvalidOperationException(
                    "The current user could not be found.");
        }

        private void ValidateChoices(StudentProfile profile)
        {
            if (!FormRules.Campuses.Contains(profile.Campus))
            {
                ModelState.AddModelError(
                    nameof(StudentProfile.Campus),
                    "Choose a campus from the list.");
            }

            if (!FormRules.Colleges.Any(college => college.Code == profile.College))
            {
                ModelState.AddModelError(
                    nameof(StudentProfile.College),
                    "Choose a college from the list.");
            }

            if (!FormRules.IncomeBrackets.Contains(profile.IncomeBracket))
            {
                ModelState.AddModelError(
                    nameof(StudentProfile.IncomeBracket),
                    "Choose an income bracket from the list.");
            }

            if (!AllowedEnrollmentStatuses.Contains(profile.EnrollmentStatus))
            {
                ModelState.AddModelError(
                    nameof(StudentProfile.EnrollmentStatus),
                    "Choose a valid enrollment status.");
            }

            if (profile.EnrollmentStatus == "Enrolled" || profile.EnrollmentStatus == "LOA")
            {
                if (string.IsNullOrWhiteSpace(profile.EnrolledSchoolYear))
                {
                    ModelState.AddModelError(
                        nameof(StudentProfile.EnrolledSchoolYear),
                        "Select your School Year.");
                }

                if (string.IsNullOrWhiteSpace(profile.EnrolledSemester))
                {
                    ModelState.AddModelError(
                        nameof(StudentProfile.EnrolledSemester),
                        "Select your Semester.");
                }
            }
            else
            {
                profile.EnrolledSchoolYear = null;
                profile.EnrolledSemester = null;
            }
        }

        // The student number given at registration is reserved for this account,
        // and no one else may use it.
        private async Task CheckNumberAsync(string userId, StudentProfile profile, int? exceptProfileId)
        {
            var reserved = await _profiles.GetRegisteredNumberAsync(userId);
            ViewBag.NumberLocked = reserved != null;

            if (reserved != null && reserved != profile.StudentNumber)
            {
                profile.StudentNumber = reserved;
                ModelState.Remove(nameof(StudentProfile.StudentNumber));
                ModelState.AddModelError(nameof(StudentProfile.StudentNumber),
                    "Use the student number registered to your account.");
            }
            else if (await _profiles.IsNumberTakenAsync(profile.StudentNumber, userId, exceptProfileId))
            {
                ModelState.AddModelError(nameof(StudentProfile.StudentNumber),
                    "This PUP student number is already registered.");
            }
        }

        private static string CleanNumber(string? studentNumber)
        {
            return studentNumber?.Trim().ToUpperInvariant() ?? string.Empty;
        }

        public async Task<IActionResult> Index()
        {
            return View(await _profiles.GetForUserAsync(CurrentUserId()));
        }

        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var profile = await _profiles.FindOwnedAsync(id.Value, CurrentUserId());

            if (profile == null)
            {
                return NotFound();
            }

            return View(profile);
        }

        public async Task<IActionResult> Create()
        {
            var userId = CurrentUserId();

            if (await _profiles.HasProfileAsync(userId))
            {
                return RedirectToAction(nameof(Index));
            }

            var reserved = await _profiles.GetRegisteredNumberAsync(userId);
            ViewBag.NumberLocked = reserved != null;
            return View(new StudentProfile { StudentNumber = reserved ?? "" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            [Bind(
                "StudentNumber,Campus,College,Program,YearLevel,Gwa,IncomeBracket,EnrollmentStatus,EnrolledSchoolYear,EnrolledSemester")]
            StudentProfile profile)
        {
            var userId = CurrentUserId();

            profile.UserId = userId;
            profile.StudentNumber = CleanNumber(profile.StudentNumber);

            ModelState.Remove(nameof(StudentProfile.UserId));

            if (await _profiles.HasProfileAsync(userId))
            {
                return RedirectToAction(nameof(Index));
            }

            await CheckNumberAsync(userId, profile, null);
            ValidateChoices(profile);

            if (!ModelState.IsValid)
            {
                return View(profile);
            }

            await _profiles.CreateAsync(profile, userId);

            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var userId = CurrentUserId();
            var profile = await _profiles.FindOwnedAsync(id.Value, userId);

            if (profile == null)
            {
                return NotFound();
            }

            ViewBag.NumberLocked = await _profiles.GetRegisteredNumberAsync(userId) != null;
            return View(profile);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            int id,
            [Bind(
                "StudentProfileId,StudentNumber,Campus,College,Program,YearLevel,Gwa,IncomeBracket,EnrollmentStatus,EnrolledSchoolYear,EnrolledSemester")]
            StudentProfile profile)
        {
            if (id != profile.StudentProfileId)
            {
                return NotFound();
            }

            var userId = CurrentUserId();

            profile.UserId = userId;
            profile.StudentNumber = CleanNumber(profile.StudentNumber);

            ModelState.Remove(nameof(StudentProfile.UserId));

            if (await _profiles.FindOwnedAsync(id, userId) == null)
            {
                return NotFound();
            }

            await CheckNumberAsync(userId, profile, id);
            ValidateChoices(profile);

            if (!ModelState.IsValid)
            {
                return View(profile);
            }

            await _profiles.UpdateAsync(id, userId, profile);

            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var profile = await _profiles.FindOwnedAsync(id.Value, CurrentUserId());

            if (profile == null)
            {
                return NotFound();
            }

            return View(profile);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var outcome = await _profiles.DeleteAsync(id, CurrentUserId());

            if (outcome == DeleteOutcome.HasApplications)
            {
                TempData["Error"] =
                    "Your profile has scholarship applications, so it cannot be deleted. Edit it instead.";
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
