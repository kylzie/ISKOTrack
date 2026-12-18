using ISKOTrack.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ISKOTrack.Controllers;

public class VerificationController(EmailCodes codes, AccountLookup lookup,
    ILogger<VerificationController> logger, IWebHostEnvironment environment) : Controller
{
    public const string WebmailMessage = "A code cannot be sent to a PUP webmail. Use your personal Gmail (name@gmail.com) or your student number.";

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("verification")]
    public async Task<IActionResult> Send(string purpose, string? identifier, string? accountType)
    {
        if (accountType is not ("Student" or "Faculty") || string.IsNullOrWhiteSpace(identifier))
        {
            if (environment.IsDevelopment()) logger.LogInformation("OTP: MISSING_ROLE_OR_IDENTIFIER");
            return BadRequest();
        }
        string? email;
        // The code goes to a personal Gmail, never to a PUP webmail.
        if (accountType == "Student" && EmailCodes.IsStudentEmail(identifier?.Trim()))
            return BadRequest(WebmailMessage);
        if (purpose == EmailCodes.Registration && accountType == "Student")
        {
            email = identifier?.Trim();
            if (!EmailCodes.IsPersonalGmail(email))
                return BadRequest("Enter your personal Gmail address.");
        }
        else if (purpose == EmailCodes.Login)
            email = (await lookup.FindAsync(identifier, accountType))?.Email;
        else return BadRequest();

        try
        {
            if (email != null)
            {
                var sent = await codes.SendAsync(purpose, email);
                if (environment.IsDevelopment())
                    logger.LogInformation("OTP: {Result}", sent ? "SMTP_ACCEPTED" : "COOLDOWN");
            }
        }
        catch (Exception error)
        {
            logger.LogWarning("OTP: DELIVERY_FAILED ({Type}).", error.GetType().Name);
            return StatusCode(503, "Email delivery is unavailable. Please contact the administrator.");
        }
        return Ok("If eligible, check your inbox and spam folder. Codes expire in 5 minutes. Wait 60 seconds before resending.");
    }
}
