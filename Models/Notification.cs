using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Models;

public enum NoticeKind { Application, Document, Announcement, Deadline, Availability, Match }

[Index(nameof(StudentProfileId), nameof(ReadAtUtc))]
[Index(nameof(StudentProfileId), nameof(CreatedAtUtc), nameof(NotificationId))]
[Index(nameof(StudentProfileId), nameof(ReminderKey), IsUnique = true)]
public class Notification
{
    public int NotificationId { get; set; }
    public int StudentProfileId { get; set; }
    public StudentProfile StudentProfile { get; set; } = null!;
    public NoticeKind Kind { get; set; }

    [Required, MaxLength(1600)]
    public string Message { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAtUtc { get; set; }

    public int? ApplicationId { get; set; }
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public ScholarshipApplication? Application { get; set; }
    public int? AnnouncementId { get; set; }
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public Announcement? Announcement { get; set; }
    public int? ScholarshipId { get; set; }
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public Scholarship? Scholarship { get; set; }
    [MaxLength(100)]
    public string? ReminderKey { get; set; }

    public string Category => Kind switch
    {
        NoticeKind.Application => "Application status",
        NoticeKind.Document => "Document review",
        NoticeKind.Announcement => "Announcement",
        NoticeKind.Match => "Scholarship match",
        _ => Kind.ToString()
    };
}

public class NotificationPreferences
{
    [Key, ForeignKey(nameof(StudentProfile)), DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int StudentProfileId { get; set; }
    public StudentProfile StudentProfile { get; set; } = null!;
    public bool ApplicationUpdates { get; set; } = true;
    public bool DocumentReviews { get; set; } = true;
    public bool Availability { get; set; } = true;
    public bool Matches { get; set; }
    public bool SevenDays { get; set; } = true;
    public bool ThreeDays { get; set; } = true;
    public bool OneDay { get; set; } = true;
}

public record NotificationInbox(
    List<Notification> Items, NotificationPreferences Preferences,
    string Filter, int PageNumber, bool HasNext, int Unread, bool HasProfile);

public record NotificationChoices(bool ApplicationUpdates, bool DocumentReviews,
    bool Availability, bool Matches, bool SevenDays, bool ThreeDays, bool OneDay);
