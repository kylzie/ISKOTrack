using ISKOTrack.Models;

namespace ISKOTrack.Services;

public enum DeleteOutcome
{
    Deleted,
    NotFound,
    HasApplications
}

// Reads and changes scholarships. Controllers depend on this interface, not on the database,
// so the rules can be tested on their own (Dependency Inversion).
public interface IScholarshipService
{
    Task<List<Scholarship>> GetListAsync(bool includeUnpublished);

    Task<Scholarship?> FindAsync(int id);

    Task<HashSet<int>> GetSavedIdsAsync(string userId);

    Task<bool> IsSavedAsync(int scholarshipId, string userId);

    Task<bool> HasAppliedAsync(int scholarshipId, string userId);

    Task CreateAsync(Scholarship scholarship);

    // Returns false when no scholarship has that id.
    Task<bool> UpdateAsync(int id, Scholarship values);

    Task<DeleteOutcome> DeleteAsync(int id);
}
