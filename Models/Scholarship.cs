using System.ComponentModel.DataAnnotations;

namespace ISKOTrack.Models;

public class Scholarship
{
    public int ScholarshipId { get; set; }

    [Required]
    [StringLength(150)]
    public string Title { get; set; } = string.Empty;

    [Required]
    [StringLength(150)]
    public string Provider { get; set; } = string.Empty;

    public string? Description { get; set; }

    [DataType(DataType.Date)]
    public DateTime Deadline { get; set; }

    public ICollection<ScholarshipRequirement> Requirements { get; set; }
        = new List<ScholarshipRequirement>();

    public ICollection<EligibilityCriterion> EligibilityCriteria { get; set; }
        = new List<EligibilityCriterion>();
}