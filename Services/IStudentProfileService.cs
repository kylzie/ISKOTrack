using ISKOTrack.Models;

namespace ISKOTrack.Services;

// Each student keeps one profile. Every method only touches the given user's own profile.
public interface IStudentProfileService
{
    Task<List<StudentProfile>> GetForUserAsync(string userId);

    // Returns the profile only if it belongs to this user.
    Task<StudentProfile?> FindOwnedAsync(int profileId, string userId);

    Task<bool> HasProfileAsync(string userId);

    // The PUP student number given at registration, or null if none was given.
    Task<string?> GetRegisteredNumberAsync(string userId);

    // True when another account or another profile already uses this student number.
    Task<bool> IsNumberTakenAsync(string studentNumber, string userId, int? exceptProfileId = null);

    Task CreateAsync(StudentProfile profile, string userId);

    // Returns false when the profile does not exist or belongs to someone else.
    Task<bool> UpdateAsync(int profileId, string userId, StudentProfile values);

    // Blocked while the profile has scholarship applications.
    Task<DeleteOutcome> DeleteAsync(int profileId, string userId);
}
