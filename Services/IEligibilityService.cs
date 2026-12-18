using ISKOTrack.Models;

namespace ISKOTrack.Services;

// Reads and changes the eligibility rules of a scholarship.
public interface IEligibilityService
{
    Task<Scholarship?> FindScholarshipAsync(int scholarshipId);

    Task<List<EligibilityCriterion>> GetCriteriaAsync(int scholarshipId);

    // A rule with its scholarship, or null when the id and scholarship do not belong together.
    Task<EligibilityCriterion?> FindAsync(int id, int? scholarshipId = null);

    Task AddAsync(EligibilityCriterion criterion);

    // Returns false when the rule is not found.
    Task<bool> UpdateAsync(int id, int scholarshipId, EligibilityCriterion values);

    Task<bool> DeleteAsync(int id, int scholarshipId);
}
