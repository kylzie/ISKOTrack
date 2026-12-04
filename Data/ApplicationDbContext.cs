using ISKOTrack.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Data
{
    public class ApplicationDbContext
        : IdentityDbContext<ApplicationUser>
    {
        public ApplicationDbContext(
            DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        public DbSet<Scholarship> Scholarships { get; set; } = null!;

        public DbSet<StudentProfile> StudentProfiles { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<StudentProfile>()
                .HasIndex(profile => profile.UserId)
                .IsUnique();

            builder.Entity<StudentProfile>()
                .HasIndex(profile => profile.StudentNumber)
                .IsUnique();

            builder.Entity<StudentProfile>()
                .Property(profile => profile.Gwa)
                .HasPrecision(3, 2);

            builder.Entity<StudentProfile>()
                .HasOne(profile => profile.User)
                .WithOne()
                .HasForeignKey<StudentProfile>(
                    profile => profile.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}