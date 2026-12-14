using Microsoft.AspNetCore.Http;

namespace ISKOTrack.Models;

public class ApplicationSubmissionViewModel
{
    public Scholarship Scholarship { get; set; } = null!;
    public List<ScholarshipRequirement> Requirements { get; set; } = new();
}

public class ApplicationUpload
{
    public int RequirementId { get; set; }
    public IFormFile? File { get; set; }
}
