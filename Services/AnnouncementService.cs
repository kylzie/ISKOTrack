using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Services;

public class AnnouncementService : IAnnouncementService
{
    private readonly ApplicationDbContext _context;
    private readonly NotificationService _notifications;

    public AnnouncementService(ApplicationDbContext context, NotificationService notifications)
    {
        _context = context;
        _notifications = notifications;
    }

    public Task<List<Announcement>> GetListAsync()
    {
        return _context.Announcements
            .AsNoTracking()
            .Include(item => item.PostedByUser)
            .OrderByDescending(item => item.PostedAtUtc)
            .ToListAsync();
    }

    public Task<Announcement?> FindAsync(int id)
    {
        return _context.Announcements
            .AsNoTracking()
            .Include(item => item.PostedByUser)
            .FirstOrDefaultAsync(item => item.AnnouncementId == id);
    }

    public async Task CreateAsync(
        Announcement announcement,
        string postedByUserId,
        NewImage? image,
        Func<int, string?> detailsUrlFor)
    {
        announcement.PostedByUserId = postedByUserId;
        announcement.PostedAtUtc = DateTime.UtcNow;

        if (image != null)
        {
            announcement.Image = new StoredImage { ContentType = image.ContentType, Data = image.Data };
        }

        _context.Announcements.Add(announcement);
        await _context.SaveChangesAsync();

        await _notifications.AddForAllStudentsAsync(
            NotificationKinds.Announcement,
            "New announcement",
            announcement.Title,
            detailsUrlFor(announcement.AnnouncementId));

        await _context.SaveChangesAsync();
    }

    public async Task<bool> UpdateAsync(int id, string title, string body, NewImage? image, bool removeImage)
    {
        var existing = await _context.Announcements
            .Include(item => item.Image)
            .FirstOrDefaultAsync(item => item.AnnouncementId == id);

        if (existing == null)
        {
            return false;
        }

        existing.Title = title;
        existing.Body = body;

        if (image != null || removeImage)
        {
            if (existing.Image != null)
            {
                _context.StoredImages.Remove(existing.Image);
                existing.Image = null;
            }

            if (image != null)
            {
                existing.Image = new StoredImage { ContentType = image.ContentType, Data = image.Data };
            }
        }

        await _context.SaveChangesAsync();

        return true;
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var announcement = await _context.Announcements
            .Include(item => item.Image)
            .FirstOrDefaultAsync(item => item.AnnouncementId == id);

        if (announcement == null)
        {
            return false;
        }

        if (announcement.Image != null)
        {
            _context.StoredImages.Remove(announcement.Image);
        }

        _context.Announcements.Remove(announcement);
        await _context.SaveChangesAsync();

        return true;
    }

    public Task<StoredImage?> GetImageAsync(int id)
    {
        return _context.Announcements
            .AsNoTracking()
            .Where(item => item.AnnouncementId == id && item.ImageId != null)
            .Select(item => item.Image)
            .FirstOrDefaultAsync();
    }
}
