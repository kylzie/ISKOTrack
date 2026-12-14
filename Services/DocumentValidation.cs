using ISKOTrack.Models;

namespace ISKOTrack.Services;

public static class DocumentValidation
{
    public static async Task<string?> ValidateAsync(IFormFile? file, ScholarshipRequirement requirement)
    {
        if (file == null || file.Length == 0)
            return "Please select a document.";

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var accepted = new[] { ".pdf", ".jpg", ".png" };
        var configured = (requirement.AllowedFileTypes ?? "")
            .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(value => value.Trim().TrimStart('.').ToLowerInvariant())
            .ToHashSet();

        if (!accepted.Contains(extension) ||
            (configured.Count > 0 && !configured.Contains(extension.TrimStart('.'))))
            return "Select an allowed PDF, JPG, or PNG file.";

        long maximum = Math.Min(requirement.MaxFileSizeBytes ?? 5_242_880, 5_242_880);
        if (file.Length > maximum)
            return "The file exceeds the allowed size.";
        if (Path.GetFileName(file.FileName).Length > 255)
            return "The file name is too long.";

        await using var stream = file.OpenReadStream();
        var header = new byte[8];
        var count = await stream.ReadAtLeastAsync(header, 8, throwOnEndOfStream: false);
        var valid = extension switch
        {
            ".pdf" => count >= 5 && header.AsSpan(0, 5).SequenceEqual("%PDF-"u8),
            ".jpg" => count >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => count >= 8 && header.AsSpan().SequenceEqual(
                new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            _ => false
        };
        return valid ? null : "The document contents do not match its file type.";
    }

    public static string ContentType(string filename) =>
        Path.GetExtension(filename).ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf",
            ".jpg" => "image/jpeg",
            ".png" => "image/png",
            _ => "application/octet-stream"
        };
}
