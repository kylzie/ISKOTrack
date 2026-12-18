using ISKOTrack.Models;

namespace ISKOTrack.Services;

// The admin's list of registered students, plus the two things an admin can change there:
// whether the student is verified as really enrolled, and the enrollment status itself.
public interface IStudentDirectoryService
{
    Task<List<StudentRowViewModel>> GetRowsAsync();

    // status is Pending, Verified or Rejected. Returns false when the student does not exist
    // or the status is not valid. The student gets an in-app notice when it changes.
    Task<bool> SetVerificationAsync(string userId, string status);

    // status is Enrolled, LOA or Not Enrolled. Enrolled and LOA need a school year and semester.
    // Returns an error message, or null when saved.
    Task<string?> UpdateEnrollmentAsync(int studentProfileId, string status, string? schoolYear, string? semester);
}
