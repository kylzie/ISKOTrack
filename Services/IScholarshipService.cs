using ISKOTrack.Models;

namespace ISKOTrack.Services;

// Choices for the scholarship list. Every field is optional.
public record ScholarshipFilter(
    string? College = null,          // scholarships open to this college (or to every college)
    decimal? MinAmount = null,       // award amount at least this much
    int? ClosingWithinDays = null,   // deadline within this many days from today
    bool OpenOnly = false,           // hide scholarships whose deadline has passed
    string? Sort = null)             // "deadline" (default), "amount" or "title"
{
    public bool IsEmpty => College == null && MinAmount == null && ClosingWithinDays == null
        && !OpenOnly && (Sort == null || Sort == "deadline");
}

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
    Task<List<Scholarship>> GetListAsync(bool includeUnpublished, ScholarshipFilter? filter = null, DateTime? today = null);

    Task<Scholarship?> FindAsync(int id);

    // How well a student matches each scholarship. Empty when the student has no profile.
    Task<StudentMatches> GetMatchesAsync(string? userId, IEnumerable<int> scholarshipIds);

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
