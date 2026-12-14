namespace ISKOTrack.Models;

public class PostImage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public byte[] Content { get; set; } = [];
}
