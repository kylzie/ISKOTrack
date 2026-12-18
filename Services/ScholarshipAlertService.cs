using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Services;

public class ScholarshipAlertService : IScholarshipAlertService
{
    private readonly ApplicationDbContext _context;
    private readonly NotificationService _notifications;
    private readonly IMailNotifier _mail;

    public ScholarshipAlertService(
        ApplicationDbContext context,
        NotificationService notifications,
        IMailNotifier mail)
    {
        _context = context;
        _notifications = notifications;
        _mail = mail;
    }

    public async Task<int> NotifyMatchingStudentsAsync(int scholarshipId, string? baseUrl)
    {
        var scholarship = await _context.Scholarships
            .AsNoTracking()
            .Include(item => item.EligibilityCriteria)
            .FirstOrDefaultAsync(item => item.ScholarshipId == scholarshipId);

        if (scholarship == null || !scholarship.IsAcceptingApplications(DateTime.Today))
        {
            return 0;
        }

        var key = "match:" + scholarshipId;
        var already = await AlreadyAlertedAsync(key);
        var applied = await AppliedStudentIdsAsync(scholarshipId);
        var profiles = await LoadProfilesAsync();
        var relativeUrl = "/Scholarships/Details/" + scholarshipId;
        var mails = new List<MailItem>();
        var count = 0;

        foreach (var profile in profiles)
        {
            if (already.Contains(profile.UserId) || applied.Contains(profile.UserId))
            {
                continue;
            }

            if (EligibilityMatcher.Evaluate(profile, scholarship.EligibilityCriteria).Level != MatchLevel.Eligible)
            {
                continue;
            }

            _notifications.Add(
                profile.UserId,
                NotificationKinds.Match,
                "A new scholarship matches you",
                scholarship.Title + " is open until " + scholarship.Deadline.ToString("MMM d, yyyy") + ".",
                relativeUrl,
                key);
            count++;

            if (!string.IsNullOrWhiteSpace(profile.User?.Email))
            {
                var body = EmailTemplates.Paragraph("Hi " + ApplicationUserExtensions.DisplayName(profile.User) + ",")
                    + EmailTemplates.Paragraph("A new scholarship matches your profile: " + scholarship.Title
                        + " by " + scholarship.Provider + ".")
                    + EmailTemplates.Paragraph("Apply before " + scholarship.Deadline.ToString("MMMM d, yyyy") + ".");

                mails.Add(new MailItem(
                    profile.User.Email!,
                    "New scholarship for you: " + scholarship.Title,
                    EmailTemplates.Card("A scholarship matches you", body, "View scholarship",
                        Absolute(baseUrl, relativeUrl))));
            }
        }

        await SaveAsync();
        _ = _mail.SendAsync(mails);

        return count;
    }

    public async Task<int> SendDeadlineRemindersAsync(DateTime today, int daysBefore, string? baseUrl)
    {
        var last = today.Date.AddDays(daysBefore);

        var closing = await _context.Scholarships
            .AsNoTracking()
            .Include(item => item.EligibilityCriteria)
            .Where(item => item.PublicationStatus == PublicationStatuses.Active
                && item.Deadline >= today.Date
                && item.Deadline <= last)
            .ToListAsync();

        closing = closing.Where(item => item.IsAcceptingApplications(today)).ToList();

        if (closing.Count == 0)
        {
            return 0;
        }

        var profiles = await LoadProfilesAsync();
        var mails = new List<MailItem>();
        var count = 0;

        foreach (var scholarship in closing)
        {
            var key = "remind:" + scholarship.ScholarshipId + ":" + scholarship.Deadline.ToString("yyyyMMdd");
            var already = await AlreadyAlertedAsync(key);
            var applied = await AppliedStudentIdsAsync(scholarship.ScholarshipId);

            var saved = (await _context.SavedScholarships
                .AsNoTracking()
                .Where(item => item.ScholarshipId == scholarship.ScholarshipId)
                .Select(item => item.UserId)
                .ToListAsync()).ToHashSet();

            var daysLeft = (scholarship.Deadline.Date - today.Date).Days;
            var when = daysLeft <= 0 ? "today" : daysLeft == 1 ? "tomorrow" : "in " + daysLeft + " days";
            var relativeUrl = "/Scholarships/Details/" + scholarship.ScholarshipId;

            foreach (var profile in profiles)
            {
                if (already.Contains(profile.UserId) || applied.Contains(profile.UserId))
                {
                    continue;
                }

                var relevant = saved.Contains(profile.UserId)
                    || EligibilityMatcher.Evaluate(profile, scholarship.EligibilityCriteria).Level == MatchLevel.Eligible;

                if (!relevant)
                {
                    continue;
                }

                _notifications.Add(
                    profile.UserId,
                    NotificationKinds.Deadline,
                    "A scholarship is closing soon",
                    scholarship.Title + " closes " + when + " (" + scholarship.Deadline.ToString("MMM d, yyyy") + ").",
                    relativeUrl,
                    key);
                count++;

                if (!string.IsNullOrWhiteSpace(profile.User?.Email))
                {
                    var body = EmailTemplates.Paragraph("Hi " + ApplicationUserExtensions.DisplayName(profile.User) + ",")
                        + EmailTemplates.Paragraph(scholarship.Title + " closes " + when + " ("
                            + scholarship.Deadline.ToString("MMMM d, yyyy") + ").")
                        + EmailTemplates.Paragraph("You have not applied yet. Submit your application before the deadline.");

                    mails.Add(new MailItem(
                        profile.User.Email!,
                        "Closing soon: " + scholarship.Title,
                        EmailTemplates.Card("Deadline reminder", body, "Apply now", Absolute(baseUrl, relativeUrl))));
                }
            }
        }

        await SaveAsync();
        _ = _mail.SendAsync(mails);

        return count;
    }

    private async Task<List<StudentProfile>> LoadProfilesAsync()
    {
        return await _context.StudentProfiles
            .AsNoTracking()
            .Include(profile => profile.User)
            .ToListAsync();
    }

    private async Task<HashSet<string>> AlreadyAlertedAsync(string key)
    {
        return (await _context.Notifications
            .AsNoTracking()
            .Where(item => item.DedupeKey == key)
            .Select(item => item.UserId)
            .ToListAsync()).ToHashSet();
    }

    private async Task<HashSet<string>> AppliedStudentIdsAsync(int scholarshipId)
    {
        return (await _context.Applications
            .AsNoTracking()
            .Where(item => item.ScholarshipId == scholarshipId
                && item.Status != ApplicationStatuses.Withdrawn)
            .Select(item => item.StudentProfile!.UserId)
            .ToListAsync()).ToHashSet();
    }

    private async Task SaveAsync()
    {
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Two requests alerted the same student at once. The unique index kept one.
        }
    }

    private static string? Absolute(string? baseUrl, string relativeUrl)
    {
        return string.IsNullOrWhiteSpace(baseUrl) ? null : baseUrl.TrimEnd('/') + relativeUrl;
    }
}
