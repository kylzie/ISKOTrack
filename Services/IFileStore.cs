namespace ISKOTrack.Services;

// Where uploaded files are kept. The app uses LocalFileStore; tests can swap in a fake.
public interface IFileStore
{
    // Saves the file and returns the stored path, such as /uploads/application-documents/5/abc.pdf.
    Task<string> SaveAsync(Stream content, string originalFileName, int applicationId);

    // Returns the full path on disk, or null if the stored path points outside the upload folder.
    string? GetPhysicalPath(string storedFilePath);

    void Delete(string? storedFilePath);
}
