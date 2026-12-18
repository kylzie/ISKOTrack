using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ISKOTrack.Controllers
{
    [Authorize]
    public class DashboardController : Controller
    {
        private readonly IDashboardService _dashboard;
        private readonly UserManager<ApplicationUser> _userManager;

        public DashboardController(
            IDashboardService dashboard,
            UserManager<ApplicationUser> userManager)
        {
            _dashboard = dashboard;
            _userManager = userManager;
        }

        public async Task<IActionResult> Index()
        {
            var isAdmin = User.IsInRole("Admin");
            var user = await _userManager.GetUserAsync(User);
            var displayName = user.DisplayName(isAdmin);
            var today = DateTime.Today;

            if (isAdmin)
            {
                return View("Admin", await _dashboard.BuildAdminAsync(displayName, today));
            }

            var userId = _userManager.GetUserId(User)!;

            return View("Student", await _dashboard.BuildStudentAsync(userId, displayName, user?.FirstName, today));
        }
    }
}
