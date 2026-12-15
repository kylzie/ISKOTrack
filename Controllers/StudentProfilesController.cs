using System.Linq;
using System.Threading.Tasks;
using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Controllers
{
    [Authorize(Roles = "Student")]
    public class StudentProfilesController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        public StudentProfilesController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        private string CurrentUserId()
        {
            return _userManager.GetUserId(User)
                ?? throw new System.InvalidOperationException(
                    "The current user could not be found.");
        }

        public async Task<IActionResult> Index()
        {
            var userId = CurrentUserId();

            var profiles = await _context.StudentProfiles
                .Where(profile => profile.UserId == userId)
                .ToListAsync();

            return View(profiles);
        }

        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var userId = CurrentUserId();

            var profile = await _context.StudentProfiles
                .FirstOrDefaultAsync(item =>
                    item.StudentProfileId == id &&
                    item.UserId == userId);

            if (profile == null)
            {
                return NotFound();
            }

            return View(profile);
        }

        public async Task<IActionResult> Create()
        {
            var userId = CurrentUserId();

            var existingProfile = await _context.StudentProfiles
                .FirstOrDefaultAsync(item => item.UserId == userId);

            if (existingProfile != null)
            {
                return RedirectToAction(nameof(Index));
            }

            var account = await _context.Users.SingleAsync(u => u.Id == userId);
            ViewBag.NumberLocked = account.RegisteredStudentNumber != null;
            return View(new StudentProfile { StudentNumber = account.RegisteredStudentNumber ?? "" });
        }

        private async Task<ApplicationUser> CheckNumberAsync(string userId, StudentProfile profile)
        {
            var account = await _context.Users.SingleAsync(u => u.Id == userId);
            ViewBag.NumberLocked = account.RegisteredStudentNumber != null;
            if (account.RegisteredStudentNumber is string reserved && reserved != profile.StudentNumber)
            {
                profile.StudentNumber = reserved;
                ModelState.Remove(nameof(StudentProfile.StudentNumber));
                ModelState.AddModelError(nameof(StudentProfile.StudentNumber),
                    "Use the student number registered to your account.");
            }
            else if (await _context.Users.AnyAsync(u => u.Id != userId &&
                u.RegisteredStudentNumber == profile.StudentNumber))
            {
                ModelState.AddModelError(nameof(StudentProfile.StudentNumber),
                    "This PUP student number is already registered.");
            }
            return account;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            [Bind(
                "StudentNumber,Campus,College,Program,YearLevel,Gwa,IncomeBracket")]
            StudentProfile profile)
        {
            var userId = CurrentUserId();

            profile.UserId = userId;

            profile.StudentNumber =
                profile.StudentNumber?.Trim().ToUpperInvariant()
                ?? string.Empty;

            ModelState.Remove(nameof(StudentProfile.UserId));

            var existingProfile = await _context.StudentProfiles
                .FirstOrDefaultAsync(item => item.UserId == userId);

            if (existingProfile != null)
            {
                return RedirectToAction(nameof(Index));
            }

            var account = await CheckNumberAsync(userId, profile);
            var duplicateStudentNumber =
                await _context.StudentProfiles.AnyAsync(item =>
                    item.StudentNumber == profile.StudentNumber);

            if (duplicateStudentNumber)
            {
                ModelState.AddModelError(
                    "StudentNumber",
                    "This PUP student number is already registered.");
            }

            if (!ModelState.IsValid)
            {
                return View(profile);
            }

            account.RegisteredStudentNumber ??= profile.StudentNumber;
            _context.StudentProfiles.Add(profile);
            await _context.SaveChangesAsync();

            profile.MemberId =
                $"STU-{System.DateTime.UtcNow:yyyy}-{profile.StudentProfileId:D6}";

            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var userId = CurrentUserId();

            var profile = await _context.StudentProfiles
                .FirstOrDefaultAsync(item =>
                    item.StudentProfileId == id &&
                    item.UserId == userId);

            if (profile == null)
            {
                return NotFound();
            }

            ViewBag.NumberLocked = await _context.Users.AnyAsync(u =>
                u.Id == userId && u.RegisteredStudentNumber != null);
            return View(profile);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            int id,
            [Bind(
                "StudentProfileId,StudentNumber,Campus,College,Program,YearLevel,Gwa,IncomeBracket")]
            StudentProfile profile)
        {
            if (id != profile.StudentProfileId)
            {
                return NotFound();
            }

            var userId = CurrentUserId();

            profile.UserId = userId;
            profile.StudentNumber =
                profile.StudentNumber?.Trim().ToUpperInvariant()
                ?? string.Empty;

            ModelState.Remove(nameof(StudentProfile.UserId));

            var existingProfile = await _context.StudentProfiles
                .FirstOrDefaultAsync(item =>
                    item.StudentProfileId == id &&
                    item.UserId == userId);

            if (existingProfile == null)
            {
                return NotFound();
            }

            var account = await CheckNumberAsync(userId, profile);
            var duplicateStudentNumber =
                await _context.StudentProfiles.AnyAsync(item =>
                    item.StudentNumber == profile.StudentNumber &&
                    item.StudentProfileId != id);

            if (duplicateStudentNumber)
            {
                ModelState.AddModelError(
                    "StudentNumber",
                    "This PUP student number is already registered.");
            }

            if (!ModelState.IsValid)
            {
                return View(profile);
            }

            account.RegisteredStudentNumber ??= profile.StudentNumber;
            existingProfile.StudentNumber = profile.StudentNumber;
            existingProfile.Campus = profile.Campus;
            existingProfile.College = profile.College;
            existingProfile.Program = profile.Program;
            existingProfile.YearLevel = profile.YearLevel;
            existingProfile.Gwa = profile.Gwa;
            existingProfile.IncomeBracket = profile.IncomeBracket;

            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var userId = CurrentUserId();

            var profile = await _context.StudentProfiles
                .FirstOrDefaultAsync(item =>
                    item.StudentProfileId == id &&
                    item.UserId == userId);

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
            var userId = CurrentUserId();

            var profile = await _context.StudentProfiles
                .FirstOrDefaultAsync(item =>
                    item.StudentProfileId == id &&
                    item.UserId == userId);

            if (profile == null)
            {
                return NotFound();
            }

            _context.StudentProfiles.Remove(profile);
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }
    }
}