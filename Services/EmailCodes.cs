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
    private sealed record Challenge(byte[] Hash, DateTimeOffset Created, int Attempts);
    public const string Registration = "registration";
    public const string Login = "login";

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
                $"Hello, iSKO/iSKA! Here is your one-time code: {code}");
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
                entry.Attempts <= 0 || clock.GetUtcNow() - entry.Created >= TimeSpan.FromMinutes(5)) return false;
            var ok = code.Length == 6 && CryptographicOperations.FixedTimeEquals(entry.Hash, Hash(code));
            Save(id, entry with { Attempts = ok ? 0 : entry.Attempts - 1 });
            return ok;
        }
    }

    public void Dispose() => cache.Dispose();
}
