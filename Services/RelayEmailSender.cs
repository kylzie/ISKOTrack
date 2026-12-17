using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using Microsoft.AspNetCore.Identity.UI.Services;

namespace ISKOTrack.Services;

public sealed class RelayEmailSender(IConfiguration configuration) : IEmailSender
{
    public async Task SendEmailAsync(string email, string subject, string htmlMessage)
    {
        string Setting(string name) => configuration["Smtp:" + name] is { Length: > 0 } value
            ? value : throw new InvalidOperationException($"Missing SMTP setting: {name}.");

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress("ISKOTrack", Setting("From")));
        message.To.Add(new MailboxAddress("", email));
        message.Subject = subject;
        message.Body = new TextPart("html") { Text = htmlMessage };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        using var smtp = new SmtpClient();
        var port = int.Parse(Setting("Port"));
        var mode = port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
        await smtp.ConnectAsync(Setting("Host"), port, mode, timeout.Token);
        await smtp.AuthenticateAsync(Setting("Username"), Setting("Password"), timeout.Token);
        await smtp.SendAsync(new SendRequest(message), timeout.Token);
        await smtp.DisconnectAsync(true, timeout.Token);
    }
}
