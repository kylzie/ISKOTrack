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
            await sender.SendEmailAsync(email, "iSKOTrack One-time code",
                $"Kamusta! 👋 Here is your iSKOTrack OTP: <strong>{code}</strong><br><br>" +
                "Please do not share this code with anyone. This code will expire in 5 minutes. " +
                "If you didn’t request this, you can safely ignore this message.");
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
