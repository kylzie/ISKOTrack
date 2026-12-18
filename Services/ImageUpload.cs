namespace ISKOTrack.Services;

// A checked picture ready to be saved.
public record NewImage(byte[] Data, string ContentType);

// Checks an uploaded picture: PNG, JPG or WebP, up to 2 MB, and the bytes must really be an image.
public static class ImageUpload
{
    public const int MaxBytes = 2 * 1024 * 1024;

    public static async Task<(NewImage? Image, string? Error)> ReadAsync(IFormFile? file)
    {
        if (file == null || file.Length == 0)
        {
            return (null, null);
        }

        if (file.Length > MaxBytes)
        {
            return (null, "The image must be 2 MB or smaller.");
        }

        using var memory = new MemoryStream();
        await file.CopyToAsync(memory);
        var data = memory.ToArray();

        var type = Detect(data);

        return type == null
            ? (null, "Upload a PNG, JPG or WebP image.")
            : (new NewImage(data, type), null);
    }

    public static string? Detect(byte[] data)
    {
        if (data.Length >= 8 && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47)
        {
            return "image/png";
        }

        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
        {
            return "image/jpeg";
        }

        if (data.Length >= 12 && data[0] == 0x52 && data[1] == 0x49 && data[2] == 0x46 && data[3] == 0x46
            && data[8] == 0x57 && data[9] == 0x45 && data[10] == 0x42 && data[11] == 0x50)
        {
            return "image/webp";
        }

        return null;
    }
}
