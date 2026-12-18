using Microsoft.AspNetCore.Identity.UI.Services;

namespace ISKOTrack.Services;

public record MailItem(string To, string Subject, string Html);

// Sends notification emails through the same SMTP settings as the login codes.
// A failed email is logged and skipped, so it never breaks the action that caused it.
public interface IMailNotifier
{
    Task SendAsync(IEnumerable<MailItem> items);
}

public sealed class MailNotifier(IEmailSender sender, ILogger<MailNotifier> logger) : IMailNotifier
{
    public async Task SendAsync(IEnumerable<MailItem> items)
    {
        foreach (var item in items.ToList())
        {
            try
            {
                await sender.SendEmailAsync(item.To, item.Subject, item.Html);
            }
            catch (Exception error)
            {
                logger.LogWarning("Notification email was not delivered ({Type}).", error.GetType().Name);
            }
        }
    }
}

// The look shared by the notification emails: a maroon header and a white card.
// Styles are inline because mail programs ignore style sheets.
public static class EmailTemplates
{
    public static string Card(string heading, string bodyHtml, string? buttonText = null, string? buttonUrl = null)
    {
        var button = string.IsNullOrWhiteSpace(buttonUrl) || buttonUrl.StartsWith('/')
            ? ""
            : $"""<p style="margin:20px 0 0"><a href="{System.Net.WebUtility.HtmlEncode(buttonUrl)}" style="display:inline-block;background:#6b0f1a;color:#ffffff;text-decoration:none;font-weight:bold;padding:12px 22px;border-radius:10px">{System.Net.WebUtility.HtmlEncode(buttonText ?? "Open iSKOTrack")}</a></p>""";

        return $"""
            <div style="margin:0;padding:24px 12px;background:#f4efe9;font-family:Segoe UI,Arial,sans-serif;color:#2b2b2b">
              <table role="presentation" align="center" width="100%" style="max-width:480px;border-collapse:collapse">
                <tr><td style="background:#6b0f1a;color:#f9dfc0;font-size:22px;font-weight:bold;padding:16px 24px;border-radius:14px 14px 0 0">iSKOTrack</td></tr>
                <tr><td style="background:#ffffff;padding:24px;border-radius:0 0 14px 14px;font-size:15px;line-height:1.5">
                  <h2 style="margin:0 0 12px;font-size:20px;color:#1f1a1a">{System.Net.WebUtility.HtmlEncode(heading)}</h2>
                  {bodyHtml}
                  {button}
                  <p style="margin:20px 0 0;font-size:13px;color:#7a6f6a">You are getting this because you have an iSKOTrack student account.</p>
                </td></tr>
              </table>
            </div>
            """;
    }

    public static string Paragraph(string text) =>
        $"<p style=\"margin:0 0 10px\">{System.Net.WebUtility.HtmlEncode(text)}</p>";
}
