#nullable disable

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Threading;
using System.Threading.Tasks;
using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ISKOTrack.Areas.Identity.Pages.Account
{
    public class RegisterModel : PageModel
    {
        private readonly ApplicationDbContext _context;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IUserStore<ApplicationUser> _userStore;
        private readonly IUserEmailStore<ApplicationUser> _emailStore;
        private readonly ILogger<RegisterModel> _logger;
        private readonly IEmailSender _emailSender;

        public RegisterModel(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager,
            IUserStore<ApplicationUser> userStore,
            SignInManager<ApplicationUser> signInManager,
            ILogger<RegisterModel> logger,
            IEmailSender emailSender)
        {
            _context = context;
            _userManager = userManager;
            _roleManager = roleManager;
            _userStore = userStore;
            _emailStore = GetEmailStore();
            _signInManager = signInManager;
            _logger = logger;
            _emailSender = emailSender;
        }

        [BindProperty]
        public InputModel Input { get; set; }

        public string ReturnUrl { get; set; }

        public IList<AuthenticationScheme> ExternalLogins { get; set; }

        public class InputModel : IValidatableObject
        {
            [Required]
            [StringLength(100)]
            [Display(Name = "First Name")]
            public string FirstName { get; set; }

            [StringLength(100)]
            [Display(Name = "Middle Name")]
            public string MiddleName { get; set; }

            [Required]
            [StringLength(100)]
            [Display(Name = "Last Name")]
            public string LastName { get; set; }

            [Required]
            [EmailAddress]
            [StringLength(256)]
            [RegularExpression(@"^[^\s@]+@[^\s@.]+(?:\.[^\s@.]+)+$", ErrorMessage = "Enter a valid email address.")]
            [Display(Name = "Email")]
            public string Email { get; set; }

            [Required]
            [StringLength(
                100,
                MinimumLength = 8,
                ErrorMessage = "The {0} must be between {2} and {1} characters long.")]
            [DataType(DataType.Password)]
            [Display(Name = "Password")]
            public string Password { get; set; }

            [DataType(DataType.Password)]
            [Required]
            [Display(Name = "Confirm password")]
            [Compare(
                nameof(Password),
                ErrorMessage = "The password and confirmation password do not match.")]
            public string ConfirmPassword { get; set; }

            public IEnumerable<ValidationResult> Validate(ValidationContext context)
            {
                var names = new[] { nameof(FirstName), nameof(MiddleName), nameof(LastName) };
                var parts = new[] { FirstName, MiddleName, LastName };
                for (var i = 0; i < parts.Length; i++)
                {
                    var part = parts[i];
                    if (string.IsNullOrWhiteSpace(part)) continue;
                    if (!part.Any(char.IsLetter) ||
                        part.Any(c => !char.IsLetter(c) && c is not (' ' or '.' or '-')))
                        yield return new ValidationResult(
                            "Use letters, spaces, periods and hyphens only. Include at least one letter.",
                            new[] { names[i] });
                }
                var fullName = string.Join(" ", parts.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()));
                if (fullName.Length > 100)
                    yield return new ValidationResult(
                        "Full name cannot exceed 100 characters, including spaces.", new[] { nameof(LastName) });

                if (!Password.Any(c => char.IsPunctuation(c) || char.IsSymbol(c)))
                    yield return new ValidationResult("Include a symbol in your password.", new[] { nameof(Password) });
            }
        }

        public async Task OnGetAsync(string returnUrl = null)
        {
            ReturnUrl = returnUrl;

            ExternalLogins = (await _signInManager
                .GetExternalAuthenticationSchemesAsync())
                .ToList();
        }

        public async Task<IActionResult> OnPostAsync(string returnUrl = null)
        {
            returnUrl ??= Url.Content("~/");
            ReturnUrl = returnUrl;

            ExternalLogins = (await _signInManager
                .GetExternalAuthenticationSchemesAsync())
                .ToList();

            if (!ModelState.IsValid)
            {
                return Page();
            }

            if (!await _roleManager.RoleExistsAsync("Student"))
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Student role is missing. Please contact the administrator.");

                return Page();
            }

            var firstName = Input.FirstName.Trim();
            var middleName = string.IsNullOrWhiteSpace(Input.MiddleName)
                ? null
                : Input.MiddleName.Trim();
            var lastName = Input.LastName.Trim();

            var user = new ApplicationUser
            {
                FirstName = firstName,
                MiddleName = middleName,
                LastName = lastName
            };

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            await _userStore.SetUserNameAsync(
                user,
                Input.Email,
                CancellationToken.None);

            await _emailStore.SetEmailAsync(
                user,
                Input.Email,
                CancellationToken.None);

            var createResult =
                await _userManager.CreateAsync(user, Input.Password);

            if (!createResult.Succeeded)
            {
                foreach (var error in createResult.Errors)
                {
                    ModelState.AddModelError(
                        string.Empty,
                        error.Description);
                }

                return Page();
            }

            var roleResult =
                await _userManager.AddToRoleAsync(user, "Student");

            if (!roleResult.Succeeded)
            {
                foreach (var error in roleResult.Errors)
                {
                    ModelState.AddModelError(
                        string.Empty,
                        error.Description);
                }

                return Page();
            }

            await transaction.CommitAsync();

            _logger.LogInformation(
                "A new student account was created.");

            var userId = await _userManager.GetUserIdAsync(user);

            var code =
                await _userManager.GenerateEmailConfirmationTokenAsync(user);

            code = WebEncoders.Base64UrlEncode(
                Encoding.UTF8.GetBytes(code));

            var callbackUrl = Url.Page(
                "/Account/ConfirmEmail",
                pageHandler: null,
                values: new
                {
                    area = "Identity",
                    userId,
                    code,
                    returnUrl
                },
                protocol: Request.Scheme);

            await _emailSender.SendEmailAsync(
                Input.Email,
                "Confirm your email",
                $"Please confirm your account by " +
                $"<a href='{HtmlEncoder.Default.Encode(callbackUrl)}'>" +
                "clicking here</a>.");

            if (_userManager.Options.SignIn.RequireConfirmedAccount)
            {
                return RedirectToPage(
                    "RegisterConfirmation",
                    new
                    {
                        email = Input.Email,
                        returnUrl
                    });
            }

            await _signInManager.SignInAsync(
                user,
                isPersistent: false);

            return LocalRedirect(returnUrl);
        }

        private IUserEmailStore<ApplicationUser> GetEmailStore()
        {
            if (!_userManager.SupportsUserEmail)
            {
                throw new NotSupportedException(
                    "The default UI requires a user store with email support.");
            }

            return (IUserEmailStore<ApplicationUser>)_userStore;
        }
    }
}