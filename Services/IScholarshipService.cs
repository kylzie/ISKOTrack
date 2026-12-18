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

    Task CreateAsync(Scholarship scholarship, NewImage? image = null);

    // Returns false when no scholarship has that id. A new image replaces the old one;
    // removeImage deletes it.
    Task<bool> UpdateAsync(int id, Scholarship values, NewImage? image = null, bool removeImage = false);

    Task<StoredImage?> GetImageAsync(int scholarshipId);

    Task<DeleteOutcome> DeleteAsync(int id);
}
