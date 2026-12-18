using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using Microsoft.AspNetCore.Identity;

namespace ISKOTrack.Models
{
    public static class StudentVerification
    {
        public const string Pending = "Pending";
        public const string Verified = "Verified";
        public const string Rejected = "Rejected";
        public static bool IsValid(string? value) => value is Pending or Verified or Rejected;
    }

    public class ApplicationUser : IdentityUser
    {
        [StringLength(100)]
        public string? FirstName { get; set; }

        [StringLength(100)]
        public string? MiddleName { get; set; }

        [StringLength(100)]
        public string? LastName { get; set; }

        // Self-reported details. Identity.EmailConfirmed applies only to the login email.
        [StringLength(256)]
        public string? PupWebmail { get; set; }

        [StringLength(20)]
        public string? RegisteredStudentNumber { get; set; }

        // An admin confirms the student is really enrolled. Accounts that already existed stay Verified;
        // new registrations start as Pending (see Register).
        [StringLength(20)]
        public string VerificationStatus { get; set; } = StudentVerification.Verified;

        public DateTime? VerifiedAtUtc { get; set; }

        [NotMapped]
        public string FullName
        {
            get
            {
                return string.Join(
                    " ",
                    new[] { FirstName, MiddleName, LastName }
                        .Where(name => !string.IsNullOrWhiteSpace(name)));
            }
        }
    }
}