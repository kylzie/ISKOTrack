using System.ComponentModel.DataAnnotations;
using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace ISKOTrack.Areas.Identity.Pages.Account;

public class LoginModel(AccountLookup lookup, EmailCodes codes, SignInManager<ApplicationUser> signIn,
    UserManager<ApplicationUser> users) : PageModel
{
    public string AccountType => Request.Query["accountType"].ToString();

    [BindProperty, Required, StringLength(256)]
    [Display(Name = "Email or PUP Student Number")]
    public string Identifier { get; set; } = "";

    [BindProperty, Required, DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [BindProperty, Required, StringLength(7)]
    public string Code { get; set; } = "";

    [BindProperty, Display(Name = "Remember me")]
    public bool RememberMe { get; set; }

    public async Task<IActionResult> OnPostAsync(string? returnUrl)
    {
        if (AccountType is not ("Student" or "Faculty")) return BadRequest();
        if (!ModelState.IsValid) return Page();
        var user = await lookup.FindAsync(Identifier, AccountType);
        if (user != null && codes.Consume(EmailCodes.Login, user.Email!, Code))
        {
            var result = await signIn.PasswordSignInAsync(user, Password, RememberMe, lockoutOnFailure: true);
            var target = Url.IsLocalUrl(returnUrl) ? returnUrl! :
                Url.Action("Index", await users.IsInRoleAsync(user, "Admin") ? "AdminDashboard" : "StudentDashboard",
                    new { area = "" })!;
            if (result.Succeeded) return LocalRedirect(target);
            if (result.RequiresTwoFactor)
                return RedirectToPage("./LoginWith2fa", new { returnUrl = target, rememberMe = RememberMe });
            if (result.IsLockedOut) return RedirectToPage("./Lockout");
            codes.Release(EmailCodes.Login, user.Email!);
        }
        ModelState.AddModelError("", "Check your account, password and code. Request a new code if needed.");
        return Page();
    }
}
