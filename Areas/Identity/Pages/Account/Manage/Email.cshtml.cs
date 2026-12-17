using ISKOTrack.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace ISKOTrack.Areas.Identity.Pages.Account.Manage;

// Replaces the default Identity "change email" page. The login email is also where one-time codes go,
// and students must use a personal Gmail, so it is shown here but not changed by the user.
public class EmailModel(UserManager<ApplicationUser> users) : PageModel
{
    public string Email { get; private set; } = "";
    public string? PupWebmail { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await users.GetUserAsync(User);
        if (user == null) return NotFound();

        Email = user.Email ?? "";
        PupWebmail = user.PupWebmail;
        return Page();
    }
}
