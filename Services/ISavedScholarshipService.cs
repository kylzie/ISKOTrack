using ISKOTrack.Models;

namespace ISKOTrack.Services;

// A student's bookmarked scholarships.
public interface ISavedScholarshipService
{
    Task<List<SavedScholarship>> GetListAsync(string userId);

    // Returns false when the scholarship does not exist or is not Active.
    Task<bool> SaveAsync(string userId, int scholarshipId);

    Task UnsaveAsync(string userId, int scholarshipId);
}
