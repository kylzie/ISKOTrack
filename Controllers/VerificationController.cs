using ISKOTrack.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ISKOTrack.Controllers;

public class VerificationController(EmailCodes codes, AccountLookup lookup,
    ILogger<VerificationController> logger) : Controller
{
    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("verification")]
    public async Task<IActionResult> Send(string purpose, string? identifier, string? accountType)
    {
        string? email;
        if (purpose == EmailCodes.Registration && accountType == "Student")
        {
            email = identifier?.Trim();
            if (!EmailCodes.IsStudentEmail(email))
                return BadRequest("Enter your @iskolarngbayan.pup.edu.ph email address.");
        }
        else if (purpose == EmailCodes.Login)
            email = (await lookup.FindAsync(identifier, accountType))?.Email;
        else return BadRequest();

        try
        {
            if (email != null) await codes.SendAsync(purpose, email);
        }
        catch (Exception error)
        {
            logger.LogWarning("Verification delivery failed ({Type}).", error.GetType().Name);
            return StatusCode(503, "Email delivery is unavailable. Please contact the administrator.");
        }
        return Ok("If eligible, check your inbox and spam folder. Codes expire in 5 minutes. Wait 60 seconds before resending.");
    }
}
