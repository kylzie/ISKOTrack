using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISKOTrack.Controllers
{
    [Authorize(Roles = "Admin")]
    public class StudentsController : Controller
    {
        private readonly IStudentDirectoryService _students;

        public StudentsController(IStudentDirectoryService students)
        {
            _students = students;
        }

        public async Task<IActionResult> Index()
        {
            return View(await _students.GetRowsAsync());
        }

        // The Verify / Reject / Pending buttons next to each student.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> SetVerification(string userId, string status)
        {
            var saved = await _students.SetVerificationAsync(userId, status);
            TempData[saved ? "SuccessMessage" : "ErrorMessage"] = saved
                ? "Student marked as " + status.ToLowerInvariant() + "."
                : "That student could not be updated.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateEnrollmentStatus(int studentProfileId, string status, string? schoolYear, string? semester)
        {
            var error = await _students.UpdateEnrollmentAsync(studentProfileId, status, schoolYear, semester);
            TempData[error == null ? "SuccessMessage" : "ErrorMessage"] = error ?? "Enrollment status saved.";
            return RedirectToAction(nameof(Index));
        }
    }
}
