namespace ISKOTrack.Services;

// Checks every few hours and emails reminders for scholarships that close soon.
// Settings: Reminders:Enabled (default true), Reminders:DaysBefore (default 3),
// App:BaseUrl (optional, such as https://your-site, used for links in emails).
public sealed class DeadlineReminderWorker(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    ILogger<DeadlineReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Reminders:Enabled", true))
        {
            return;
        }

        try
        {
            await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);

            using var timer = new PeriodicTimer(TimeSpan.FromHours(6));

            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // The site is shutting down.
        }
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var alerts = scope.ServiceProvider.GetRequiredService<IScholarshipAlertService>();

            var sent = await alerts.SendDeadlineRemindersAsync(
                DateTime.Today,
                configuration.GetValue("Reminders:DaysBefore", 3),
                configuration["App:BaseUrl"]);

            if (sent > 0)
            {
                logger.LogInformation("Deadline reminders: {Count} sent.", sent);
            }
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogWarning("Deadline reminders failed ({Type}).", error.GetType().Name);
        }
    }
}
