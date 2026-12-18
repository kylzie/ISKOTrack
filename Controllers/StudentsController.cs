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
    }
}
