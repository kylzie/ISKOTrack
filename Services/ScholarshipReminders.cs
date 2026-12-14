using System.Globalization;
using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Services;

public class ScholarshipReminders(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<ScholarshipReminders> logger) : BackgroundService
{
    // Scholarship.Deadline is a Philippine calendar date, inclusive until midnight.
    public static DateTime PhilippineDate(DateTimeOffset now) =>
        now.ToOffset(TimeSpan.FromHours(8)).Date;

    public static bool IsClosed(DateTime deadline) =>
        deadline.Date < PhilippineDate(DateTimeOffset.UtcNow);

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15), clock);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await GenerateAsync(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>(),
                    clock.GetUtcNow(), stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception error)
            {
                logger.LogError(error, "Scholarship reminder check failed. Retrying in 15 minutes.");
            }
        } while (await timer.WaitForNextTickAsync(stop));
    }

    public static async Task GenerateAsync(ApplicationDbContext db, DateTimeOffset now,
        CancellationToken token = default)
    {
        var today = PhilippineDate(now);
        // Allow a week to catch up after downtime. Do not send stale countdowns.
        var start = today.AddDays(-7);
        var end = today.AddDays(8);
        var matchAlerts = await db.NotificationPreferences.AnyAsync(p => p.Matches, token);
        var scholarships = await db.Scholarships.AsNoTracking()
            .Where(s => s.PublicationStatus == "Active" && s.Deadline >= start && (s.Deadline < end ||
                (matchAlerts && s.EligibilityCriteria.Any())))
            .Include(s => s.EligibilityCriteria).ToListAsync(token);

        foreach (var s in scholarships)
        {
            var days = (s.Deadline.Date - today).Days;
            var checkMatches = days >= 0 && matchAlerts && s.EligibilityCriteria.Count != 0;
            if (!checkMatches && days >= 0 && days is not (1 or 3 or 7)) continue;
            var closesAtUtc = s.Deadline.Date.AddHours(16);
            var audience = db.StudentProfiles.AsNoTracking().Select(p => new
            {
                Profile = p,
                Options = db.NotificationPreferences.FirstOrDefault(x => x.StudentProfileId == p.StudentProfileId),
                Saved = db.SavedScholarships.Any(x => x.UserId == p.UserId &&
                    x.ScholarshipId == s.ScholarshipId && x.SavedAtUtc < closesAtUtc),
                Applied = db.Applications.Any(x => x.StudentProfileId == p.StudentProfileId &&
                    x.ScholarshipId == s.ScholarshipId && x.SubmittedAtUtc < closesAtUtc)
            }).Where(x => x.Saved || x.Applied || (checkMatches && x.Options != null && x.Options.Matches));

            var key = $"{s.ScholarshipId}-{s.Deadline:yyyyMMdd}";
            var sent = (await db.Notifications.AsNoTracking()
                .Where(n => n.ScholarshipId == s.ScholarshipId && n.ReminderKey != null)
                .Select(n => new { n.StudentProfileId, n.ReminderKey }).ToListAsync(token))
                .Select(n => (n.StudentProfileId, n.ReminderKey!)).ToHashSet();
            foreach (var row in await audience.ToListAsync(token))
            {
                var settings = row.Options ?? new NotificationPreferences();
                var id = row.Profile.StudentProfileId;
                void Queue(NoticeKind kind, string eventKey, string message)
                {
                    if (!sent.Add((id, eventKey))) return;
                    db.Notifications.Add(new Notification
                    {
                        StudentProfileId = id, Kind = kind, Message = message,
                        ScholarshipId = s.ScholarshipId, ReminderKey = eventKey,
                        CreatedAtUtc = now.UtcDateTime
                    });
                }

                if (days < 0)
                {
                    if (settings.Availability && (row.Saved || row.Applied))
                        Queue(NoticeKind.Availability, $"closed-{key}",
                            $"{s.Title} closed for applications on {s.Deadline:MMM d, yyyy}.");
                    continue;
                }

                var matches = checkMatches && settings.Matches && !row.Applied &&
                    s.EligibilityCriteria.All(c => Matches(row.Profile, c));
                if (matches && !row.Saved)
                    Queue(NoticeKind.Match, $"match-{s.ScholarshipId}",
                        $"{s.Title} matches your academic profile. Review the requirements.");
                bool remind = days switch
                {
                    7 => settings.SevenDays, 3 => settings.ThreeDays, 1 => settings.OneDay, _ => false
                };
                if (remind && (row.Saved || row.Applied || matches))
                    Queue(NoticeKind.Deadline, $"due-{key}-{days}",
                        $"{s.Title} closes on {s.Deadline:MMM d, yyyy} at 11:59 PM Philippine time.");
            }
            await db.SaveChangesAsync(token);
            db.ChangeTracker.Clear();
        }
    }

    private static bool Matches(StudentProfile profile, EligibilityCriterion rule)
    {
        if (rule.Field is "College" or "IncomeBracket")
        {
            var text = rule.Field == "College" ? profile.College : profile.IncomeBracket;
            return rule.Operator == "=" && string.Equals(text.Trim(), rule.RequiredValue.Trim(),
                StringComparison.OrdinalIgnoreCase);
        }

        if (rule.Field is not ("Gwa" or "YearLevel") ||
            !decimal.TryParse(rule.RequiredValue, NumberStyles.Number, CultureInfo.InvariantCulture,
                out var target)) return false;
        var value = rule.Field == "Gwa" ? profile.Gwa : profile.YearLevel;
        return rule.Operator switch
        {
            "<=" => value <= target, ">=" => value >= target, "=" => value == target, _ => false
        };
    }
}
