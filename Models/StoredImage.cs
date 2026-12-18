namespace ISKOTrack.Models;

// A picture (poster or info graphic) kept in the database, so it survives redeploys on Azure.
public class StoredImage
{
    public int StoredImageId { get; set; }

    public string ContentType { get; set; } = string.Empty;

    public byte[] Data { get; set; } = Array.Empty<byte>();
}
