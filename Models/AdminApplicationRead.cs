using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Models;

[PrimaryKey(nameof(AdminUserId), nameof(ApplicationId))]
public class AdminApplicationRead
{
    public string AdminUserId { get; set; } = string.Empty;
    public ApplicationUser AdminUser { get; set; } = null!;
    public int ApplicationId { get; set; }
    public ScholarshipApplication Application { get; set; } = null!;
    public DateTime ReadAtUtc { get; set; } = DateTime.UtcNow;
}
