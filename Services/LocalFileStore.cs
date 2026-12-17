namespace ISKOTrack.Services;

// Keeps uploaded documents under wwwroot/uploads/application-documents/{applicationId}.
public class LocalFileStore : IFileStore
{
    private readonly string _webRoot;

    public LocalFileStore(IWebHostEnvironment environment)
        : this(environment.WebRootPath)
    {
    }

    public LocalFileStore(string webRoot)
    {
        _webRoot = webRoot;
    }

    public async Task<string> SaveAsync(Stream content, string originalFileName, int applicationId)
    {
        var folder = Path.Combine(
            _webRoot,
            "uploads",
            "application-documents",
            applicationId.ToString());

        Directory.CreateDirectory(folder);

        var extension = Path.GetExtension(originalFileName).ToLowerInvariant();
        var fileName = $"{Guid.NewGuid():N}{extension}";
        var physicalPath = Path.Combine(folder, fileName);

        await using (var stream = new FileStream(physicalPath, FileMode.Create))
        {
            await content.CopyToAsync(stream);
        }

        return $"/uploads/application-documents/{applicationId}/{fileName}";
    }

    public string? GetPhysicalPath(string storedFilePath)
    {
        var webRoot = Path.GetFullPath(_webRoot + Path.DirectorySeparatorChar);

        var relativePath = storedFilePath
            .TrimStart('/')
            .Replace('/', Path.DirectorySeparatorChar);

        var physicalPath = Path.GetFullPath(Path.Combine(_webRoot, relativePath));

        if (!physicalPath.StartsWith(webRoot, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return physicalPath;
    }

    public void Delete(string? storedFilePath)
    {
        if (string.IsNullOrWhiteSpace(storedFilePath))
        {
            return;
        }

        var physicalPath = GetPhysicalPath(storedFilePath);

        if (physicalPath != null && File.Exists(physicalPath))
        {
            File.Delete(physicalPath);
        }
    }
}
