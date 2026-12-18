using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Caching.Memory;

namespace ISKOTrack.Services;

// Single-instance store. Restarting invalidates outstanding codes.
public sealed class EmailCodes(TimeProvider clock, IEmailSender sender) : IDisposable
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 10000 });
    private readonly object gate = new();
    private readonly byte[] key = RandomNumberGenerator.GetBytes(32);
    private sealed record Challenge(byte[] Hash, DateTimeOffset Created, int Attempts, bool Used = false);
    public const string Registration = "registration";
    public const string Login = "login";

    public static bool IsPersonalGmail(string? email) =>
        email is { Length: <= 256 } && Regex.IsMatch(email,
            @"\A[a-zA-Z0-9]+(?:\.[a-zA-Z0-9]+)*(?:\+[a-zA-Z0-9._-]+)?@gmail\.com\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public static bool IsStudentEmail(string? email) =>
        email is { Length: <= 256 } && Regex.IsMatch(email,
            @"\A[a-zA-Z0-9_+%-]+(?:\.[a-zA-Z0-9_+%-]+)*@iskolarngbayan\.pup\.edu\.ph\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private byte[] Hash(string value) => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(value));

    private void Save(string id, Challenge challenge) =>
        cache.Set(id, challenge, new MemoryCacheEntryOptions()
            .SetSize(1).SetAbsoluteExpiration(TimeSpan.FromMinutes(5)));

    public async Task<bool> SendAsync(string purpose, string email)
    {
        var id = purpose + ":" + email.ToUpperInvariant();
        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
        var entry = new Challenge(Hash(code), clock.GetUtcNow(), 5);
        lock (gate)
        {
            if (cache.TryGetValue<Challenge>(id, out var old) && old != null &&
                entry.Created - old.Created < TimeSpan.FromMinutes(1)) return false;
            Save(id, entry);
        }
        try
        {
            await sender.SendEmailAsync(email, "iSKOTrack One-time code", Template(purpose, code));
            return true;
        }
        catch
        {
            lock (gate)
            {
                if (ReferenceEquals(cache.Get(id), entry)) cache.Remove(id);
            }
            throw;
        }
    }

    // Inline styles and tables only: Gmail and Outlook strip <style> blocks and most layout CSS.
    internal static string Template(string purpose, string code)
    {
        var (title, action) = purpose == Registration
            ? ("Registration code", "finish creating your iSKOTrack account")
            : ("Sign-in code", "finish logging in to iSKOTrack");
        const string font = "font-family:Arial,Helvetica,sans-serif;";
        return
            $"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"background:#f4f0ea;padding:32px 12px;{font}\"><tr><td align=\"center\">" +
            "<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"max-width:480px;background:#ffffff;border-radius:12px;overflow:hidden;border:1px solid #e6ddd2;\">" +
            $"<tr><td style=\"background:#6b0f1a;padding:20px 24px;{font}font-size:22px;font-weight:bold;color:#f5d9b0;\">iSKOTrack</td></tr>" +
            $"<tr><td style=\"padding:24px;{font}color:#222;font-size:15px;line-height:1.5;\">" +
            $"<div style=\"font-size:20px;font-weight:bold;margin:0 0 12px;\">{title}</div>" +
            $"<p style=\"margin:0 0 6px;\">Kamusta! 👋</p>" +
            $"<p style=\"margin:0 0 20px;\">Here is your iSKOTrack OTP. Use this code to {action}.</p>" +
            "<table role=\"presentation\" align=\"center\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:0 auto 20px;\"><tr>" +
            $"<td style=\"border:2px dashed #c9a04a;border-radius:8px;background:#fbf3e8;padding:14px 28px;{font}font-size:32px;font-weight:bold;letter-spacing:10px;color:#6b0f1a;\">{code}</td>" +
            "</tr></table>" +
            "<p style=\"margin:0 0 8px;\">Please do not share this code with anyone. This code will expire in 5 minutes.</p>" +
            "<p style=\"margin:0;color:#777;font-size:13px;\">If you didn’t request this, you can safely ignore this message.</p>" +
            "</td></tr></table></td></tr></table>";
    }

    public bool Consume(string purpose, string email, string? input)
    {
        var id = purpose + ":" + email.ToUpperInvariant();
        var code = input?.Replace(" ", "") ?? "";
        lock (gate)
        {
            if (!cache.TryGetValue<Challenge>(id, out var entry) || entry == null ||
                entry.Used || entry.Attempts <= 0 ||
                clock.GetUtcNow() - entry.Created >= TimeSpan.FromMinutes(5)) return false;
            var ok = code.Length == 6 && CryptographicOperations.FixedTimeEquals(entry.Hash, Hash(code));
            Save(id, ok ? entry with { Used = true } : entry with { Attempts = entry.Attempts - 1 });
            return ok;
        }
    }

    // Makes a consumed code usable again when the step after it failed (e.g. a wrong password).
    // The failure still costs one attempt, so a known code cannot be used to guess passwords indefinitely.
    public void Release(string purpose, string email)
    {
        var id = purpose + ":" + email.ToUpperInvariant();
        lock (gate)
        {
            if (cache.TryGetValue<Challenge>(id, out var entry) && entry is { Used: true })
                Save(id, entry with { Used = false, Attempts = entry.Attempts - 1 });
        }
    }

    public void Dispose() => cache.Dispose();
}
