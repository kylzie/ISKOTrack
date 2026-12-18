using ISKOTrack.Models;

namespace ISKOTrack.Services;

// The admin's list of registered students.
public interface IStudentDirectoryService
{
    Task<List<StudentRowViewModel>> GetRowsAsync();
}
