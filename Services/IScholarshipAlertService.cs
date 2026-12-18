namespace ISKOTrack.Services;

// Tells students about scholarships: a new scholarship that matches their profile, and
// a reminder a few days before a scholarship closes. Both are sent in the app and by email.
public interface IScholarshipAlertService
{
    // Alerts every student whose profile fully matches the scholarship. Each student is told once.
    // Returns how many students were alerted. baseUrl, such as https://site, makes links in emails.
    Task<int> NotifyMatchingStudentsAsync(int scholarshipId, string? baseUrl);

    // Reminds students who saved the scholarship or match it, and have not applied, when it
    // closes within daysBefore days. Each student gets one reminder per scholarship.
    Task<int> SendDeadlineRemindersAsync(DateTime today, int daysBefore, string? baseUrl);
}
