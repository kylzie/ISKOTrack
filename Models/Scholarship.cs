using System.ComponentModel.DataAnnotations;

using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ISKOTrack.Models;

public class Scholarship
{
    [BindNever, ConcurrencyCheck]
    public Guid? ImageId { get; set; }

    public int ScholarshipId { get; set; }

    [Required]
    [BindRequired]
    [StringLength(20)]
    [RegularExpression("^(Draft|Active|Inactive)$", ErrorMessage = "Select Draft, Active, or Inactive.")]
    [Display(Name = "Publication Status")]
    public string PublicationStatus { get; set; } = "Active";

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
