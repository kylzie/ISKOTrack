using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Services;

// Queue changes in the caller's DbContext so a failed review cannot deliver a notification.
public static class NotificationEvents
{
    public static async Task QueueStatusAsync(this ApplicationDbContext db,
        ScholarshipApplication application, string title, ApplicationDocument? document = null)
    {
        var profileId = application.StudentProfileId;
        var options = await db.NotificationPreferences.FindAsync(profileId) ?? new NotificationPreferences();
        if (document == null ? !options.ApplicationUpdates : !options.DocumentReviews)
            return;

        var status = document?.Status ?? application.Status;
        var subject = document?.Requirement?.Name ?? "Application";
        var remarks = document == null ? application.AdminRemarks : document.AdminRemarks;
        var message = $"{title} — {subject}: {status}.";
        if (!string.IsNullOrWhiteSpace(remarks)) message += " " + remarks.Trim();
        db.Notifications.Add(new Notification
        {
            StudentProfileId = profileId, Application = application, Message = message,
            Kind = document == null ? NoticeKind.Application : NoticeKind.Document
        });
    }

    public static async Task QueueAnnouncementAsync(this ApplicationDbContext db, Announcement item)
    {
        var recipients = await db.StudentProfiles.Select(p => p.StudentProfileId).ToListAsync();
        foreach (var id in recipients)
            db.Notifications.Add(new Notification
            {
                StudentProfileId = id, Announcement = item,
                Kind = NoticeKind.Announcement, Message = item.Title
            });
    }
}
