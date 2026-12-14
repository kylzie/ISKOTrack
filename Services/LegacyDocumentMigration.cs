using System.Security.Cryptography;
using System.Text.RegularExpressions;
using ISKOTrack.Data;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Services;

public partial class LegacyDocumentMigration(
    IServiceScopeFactory scopeFactory,
    IWebHostEnvironment environment,
    ILogger<LegacyDocumentMigration> logger) : BackgroundService
{
    [GeneratedRegex(@"^/uploads/application-documents/([0-9]+)/([a-f0-9]{32}\.[a-z0-9]{1,16})$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LegacyPath();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await MoveAsync(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>(),
                environment, logger, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            logger.LogError(ex, "Legacy document migration failed. It will be retried at the next startup.");
        }
    }

    public static async Task MoveAsync(ApplicationDbContext db, IWebHostEnvironment env,
        ILogger logger, CancellationToken cancellationToken = default)
    {
        var paths = await db.ApplicationDocuments.AsNoTracking()
            .Where(d => d.StoredFilePath.StartsWith("/uploads/application-documents/"))
            .Select(d => d.StoredFilePath).Distinct().ToListAsync(cancellationToken);

        foreach (var oldPath in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var match = LegacyPath().Match(oldPath);
            if (!match.Success)
            {
                logger.LogWarning("A legacy document has an unsupported path. It was left unchanged.");
                continue;
            }

            var sourceFolder = Path.Combine(env.WebRootPath, "uploads", "application-documents", match.Groups[1].Value);
            var source = Path.Combine(sourceFolder, match.Groups[2].Value);
            var privateFolder = Path.Combine(env.ContentRootPath, "App_Data", "application-documents");
            string? destination = null;
            var updated = false;
            var updateAttempted = false;
            try
            {
                if (!File.Exists(source))
                {
                    logger.LogWarning("A legacy document file was not found. Its database record was left unchanged.");
                    continue;
                }
                var folders = new[] {
                    env.WebRootPath,
                    Path.Combine(env.WebRootPath, "uploads"),
                    Path.Combine(env.WebRootPath, "uploads", "application-documents"),
                    sourceFolder
                };
                if (folders.Any(f => (File.GetAttributes(f) & FileAttributes.ReparsePoint) != 0) ||
                    (File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
                {
                    logger.LogWarning("A legacy document uses a symbolic link. It was left unchanged.");
                    continue;
                }

                Directory.CreateDirectory(privateFolder);
                if ((File.GetAttributes(env.ContentRootPath) & FileAttributes.ReparsePoint) != 0 ||
                    (File.GetAttributes(Path.Combine(env.ContentRootPath, "App_Data")) & FileAttributes.ReparsePoint) != 0 ||
                    (File.GetAttributes(privateFolder) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Private document folder cannot be a symbolic link.");

                var newName = Guid.NewGuid().ToString("N") + Path.GetExtension(source).ToLowerInvariant();
                destination = Path.Combine(privateFolder, newName);
                await using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
                await using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await input.CopyToAsync(output, cancellationToken);
                }

                byte[] sourceHash;
                byte[] destinationHash;
                await using (var input = File.OpenRead(source))
                    sourceHash = await SHA256.HashDataAsync(input, cancellationToken);
                await using (var output = File.OpenRead(destination))
                    destinationHash = await SHA256.HashDataAsync(output, cancellationToken);
                if (!CryptographicOperations.FixedTimeEquals(sourceHash, destinationHash))
                    throw new IOException("Document copy verification failed.");

                var newPath = "/private-application-documents/" + newName;
                updateAttempted = true;
                var count = await db.ApplicationDocuments
                    .Where(d => d.StoredFilePath == oldPath)
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.StoredFilePath, newPath), cancellationToken);
                updated = count > 0;
                if (!updated)
                {
                    File.Delete(destination);
                    continue;
                }

                // Remove the public copy only after the verified copy is recorded.
                if (!await db.ApplicationDocuments.AsNoTracking().AnyAsync(d => d.StoredFilePath == oldPath, cancellationToken))
                    File.Delete(source);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                if (!updateAttempted && destination != null && File.Exists(destination)) File.Delete(destination);
                throw;
            }
            catch (Exception ex)
            {
                if (!updateAttempted && destination != null && File.Exists(destination))
                {
                    try { File.Delete(destination); }
                    catch (IOException) { }
                }
                logger.LogError(ex, "A legacy document could not be migrated. Check server storage and logs.");
            }
        }
    }
}
