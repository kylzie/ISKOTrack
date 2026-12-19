#nullable disable

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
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
        private readonly EmailCodes _codes;

        public RegisterModel(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager,
            IUserStore<ApplicationUser> userStore,
            SignInManager<ApplicationUser> signInManager,
            ILogger<RegisterModel> logger,
            EmailCodes codes)
        {
            _context = context;
            _userManager = userManager;
            _roleManager = roleManager;
            _userStore = userStore;
            _emailStore = GetEmailStore();
            _signInManager = signInManager;
            _logger = logger;
            _codes = codes;
        }

        public string AccountType => Request.Query["accountType"].ToString();

        [BindProperty]
        public InputModel Input { get; set; }

        [BindProperty, Required, StringLength(7)]
        public string Code { get; set; }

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
            [Display(Name = "Personal Gmail")]
            public string Email { get; set; }

            [Required, EmailAddress, StringLength(256)]
            [Display(Name = "PUP webmail")]
            public string PupWebmail { get; set; }

            [Required, StringLength(20)]
            [RegularExpression(@"^[0-9]{4}-[0-9]{5}-[A-Za-z]{2}-[0-9]$", ErrorMessage = "Use format 2025-04611-MN-0.")]
            [Display(Name = "PUP student number")]
            public string StudentNumber { get; set; }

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

            // Data Privacy Act (RA 10173): the student must agree before any data is saved.
            [Display(Name = "Privacy consent")]
            public bool AgreeToPrivacy { get; set; }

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

                if (!AgreeToPrivacy)
                    yield return new ValidationResult(
                        "Please agree to the Privacy Notice to create your account.", new[] { nameof(AgreeToPrivacy) });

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
            if (AccountType != "Student") return BadRequest();
            returnUrl ??= Url.Content("~/");
            ReturnUrl = returnUrl;

            ExternalLogins = (await _signInManager
                .GetExternalAuthenticationSchemesAsync())
                .ToList();

            if (!ModelState.IsValid)
            {
                return Page();
            }

            Input.Email = Input.Email.Trim().ToLowerInvariant();
            var webmail = Input.PupWebmail.Trim().ToLowerInvariant();
            var number = Input.StudentNumber.Trim().ToUpperInvariant();
            if (!EmailCodes.IsPersonalGmail(Input.Email))
                ModelState.AddModelError("Input.Email", "Use your personal @gmail.com address.");
            if (!EmailCodes.IsStudentEmail(webmail))
                ModelState.AddModelError("Input.PupWebmail", "Enter your @iskolarngbayan.pup.edu.ph webmail.");
            if (!ModelState.IsValid) return Page();

            if (!_codes.Consume(EmailCodes.Registration, Input.Email, Code))
            {
                ModelState.AddModelError(nameof(Code), "Invalid or expired code. Request a new code if needed.");
                return Page();
            }

            var normalizedWebmail = _userManager.NormalizeEmail(webmail);
            if (await _context.Users.AnyAsync(u => u.PupWebmail == webmail ||
                    u.NormalizedEmail == normalizedWebmail || u.RegisteredStudentNumber == number) ||
                await _context.StudentProfiles.AnyAsync(p => p.StudentNumber == number))
            {
                ModelState.AddModelError(string.Empty,
                    "These student details are already registered. Use your existing account or contact support.");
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
                EmailConfirmed = true,
                VerificationStatus = StudentVerification.Pending,
                RegisteredStudentNumber = number,
                PupWebmail = webmail,
                FirstName = firstName,
                MiddleName = middleName,
                LastName = lastName
            };

            // The account and its Student role are saved together. Azure SQL retries a dropped
            // connection, so the transaction runs inside the execution strategy.
            var strategy = _context.Database.CreateExecutionStrategy();

            var errors = await strategy.ExecuteAsync(async () =>
            {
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

                IdentityResult createResult;
                try
                {
                    createResult = await _userManager.CreateAsync(user, Input.Password);
                }
                catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
                {
                    return new List<string> { "This email or student information is already registered." };
                }

                if (!createResult.Succeeded)
                {
                    return createResult.Errors.Select(error => error.Description).ToList();
                }

                var roleResult =
                    await _userManager.AddToRoleAsync(user, "Student");

                if (!roleResult.Succeeded)
                {
                    return roleResult.Errors.Select(error => error.Description).ToList();
                }

                await transaction.CommitAsync();

                return new List<string>();
            });

            if (errors.Count > 0)
            {
                foreach (var error in errors)
                {
                    ModelState.AddModelError(string.Empty, error);
                }

                return Page();
            }

            _logger.LogInformation(
                "A new student account was created.");

            // The Gmail code already proved the student owns this address, so sign them in
            // and take them straight to their dashboard instead of asking them to log in again.
            await _signInManager.SignInAsync(user, isPersistent: false);

            return RedirectToAction("Index", "Dashboard", new { area = "" });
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