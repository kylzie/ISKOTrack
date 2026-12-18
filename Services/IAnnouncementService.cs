using ISKOTrack.Models;

namespace ISKOTrack.Services;

// Announcements posted by admins. Posting one also alerts every student in the app.
public interface IAnnouncementService
{
    Task<List<Announcement>> GetListAsync();

    Task<Announcement?> FindAsync(int id);

    // detailsUrlFor builds the link students open from their alert.
    Task CreateAsync(Announcement announcement, string postedByUserId, NewImage? image, Func<int, string?> detailsUrlFor);

    // Returns false when no announcement has that id.
    Task<bool> UpdateAsync(int id, string title, string body, NewImage? image, bool removeImage);

    Task<bool> DeleteAsync(int id);

    Task<StoredImage?> GetImageAsync(int id);
}
