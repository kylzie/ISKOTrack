using System.ComponentModel.DataAnnotations;
using ISKOTrack.Models;
using ISKOTrack.Services;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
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
        if (AccountType == "Student" && EmailCodes.IsStudentEmail(Identifier.Trim()))
            ModelState.AddModelError(nameof(Identifier), "Do not log in with your PUP webmail. Use your personal Gmail or your student number.");
        if (!ModelState.IsValid) return Page();
        var user = await lookup.FindAsync(Identifier, AccountType);
        if (user != null && codes.Consume(EmailCodes.Login, user.Email!, Code))
        {
            var result = await signIn.PasswordSignInAsync(user, Password, RememberMe, lockoutOnFailure: true);
            var target = Url.IsLocalUrl(returnUrl) ? returnUrl! :
                Url.Action("Index", "Dashboard", new { area = "" })!;
            if (result.Succeeded) return LocalRedirect(target);
            if (result.RequiresTwoFactor)
                return RedirectToPage("./LoginWith2fa", new { returnUrl = target, rememberMe = RememberMe });
            if (result.IsLockedOut) return RedirectToPage("./Lockout");
            codes.Release(EmailCodes.Login, user.Email!);
        }
        ModelState.AddModelError("", "Check your account, password and code. Request a new code if needed.");
        return Page();
    }

    // ---- Sign in with Google (students who are already registered) ----

    public bool GoogleEnabled { get; private set; }

    public async Task<bool> IsGoogleEnabledAsync() =>
        GoogleEnabled = (await signIn.GetExternalAuthenticationSchemesAsync()).Any(s => s.Name == "Google");

    public async Task<IActionResult> OnPostGoogleAsync(string? returnUrl)
    {
        if (AccountType != "Student" || !await IsGoogleEnabledAsync()) return NotFound();
        var redirect = Url.Page("./Login", "GoogleCallback", new { returnUrl, accountType = "Student" });
        var properties = signIn.ConfigureExternalAuthenticationProperties("Google", redirect);
        return new ChallengeResult("Google", properties);
    }

    // Google only proves who the person is. The email must belong to a student account that
    // already exists; nothing is created here.
    public async Task<IActionResult> OnGetGoogleCallbackAsync(string? returnUrl, string? remoteError)
    {
        if (AccountType != "Student" || !await IsGoogleEnabledAsync()) return NotFound();
        var info = await signIn.GetExternalLoginInfoAsync();
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        var email = info?.Principal.FindFirstValue(ClaimTypes.Email);
        if (remoteError != null || info == null || string.IsNullOrWhiteSpace(email))
        {
            ModelState.AddModelError("", "Google sign-in did not finish. Please try again.");
            return Page();
        }
        var user = await lookup.FindAsync(email, "Student");
        if (user == null)
        {
            ModelState.AddModelError("", "That Google account is not a registered student account. Register first with your personal Gmail.");
            return Page();
        }
        if (await users.IsLockedOutAsync(user)) return RedirectToPage("./Lockout");
        if (await users.GetTwoFactorEnabledAsync(user))
        {
            ModelState.AddModelError("", "This account uses two-factor sign-in. Log in with your password and code instead.");
            return Page();
        }
        await signIn.SignInAsync(user, isPersistent: false, authenticationMethod: "Google");
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : Url.Action("Index", "Dashboard", new { area = "" })!);
    }
}
