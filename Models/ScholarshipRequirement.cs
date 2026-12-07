using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ISKOTrack.Models;

public class ScholarshipRequirement
{
    [Key]
    public int RequirementId { get; set; }

    [Required]
    public int ScholarshipId { get; set; }

    [ForeignKey(nameof(ScholarshipId))]
    public Scholarship? Scholarship { get; set; }

    [Required]
    [StringLength(200)]
    public string Name { get; set; } = string.Empty;

    public bool IsRequired { get; set; } = true;

    [StringLength(200)]
    public string? AllowedFileTypes { get; set; }

    public int? MaxFileSizeBytes { get; set; }
}