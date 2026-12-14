using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

namespace ISKOTrack.Services;

public static class PostImages
{
    public static async Task<PostImage?> ReadAsync(IFormFile? image, bool remove, ModelStateDictionary state)
    {
        if (image == null || !state.IsValid) return null;
        PostImage? Reject(string message)
        {
            state.AddModelError("image", message);
            return null;
        }

        if (remove) return Reject("Choose a new image or remove the current one, not both.");
        if (image.Length is <= 0 or > 5242880)
            return Reject("Choose a non-empty image up to 5 MB.");
        var format = Path.GetExtension(image.FileName).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "JPEG",
            ".png" => "PNG",
            _ => null
        };
        const string invalid = "Choose a valid JPEG or PNG image with a matching extension.";
        if (format == null) return Reject(invalid);

        try
        {
            using var input = image.OpenReadStream();
            var options = new DecoderOptions { MaxFrames = 1 };
            if (Image.DetectFormat(input).Name != format) return Reject(invalid);
            input.Position = 0;
            var info = Image.Identify(options, input);
            if ((long)info.Width * info.Height > 20000000 || Math.Max(info.Width, info.Height) > 8192)
                return Reject("Choose an image up to 20 megapixels and 8192 pixels per side.");
            input.Position = 0;
            using var picture = await Image.LoadAsync(options, input);
            picture.Mutate(x => x.AutoOrient());
            if (Math.Max(picture.Width, picture.Height) > 1600)
                picture.Mutate(x => x.Resize(new ResizeOptions
            {
                Mode = ResizeMode.Max,
                Size = new Size(1600, 1600),
                Sampler = KnownResamplers.Bicubic
            }));
            using var output = new MemoryStream();
            await picture.SaveAsWebpAsync(output, new WebpEncoder { Quality = 85, SkipMetadata = true });
            return new PostImage { Content = output.ToArray() };
        }
        catch (Exception ex) when (ex is ImageFormatException or NotSupportedException or ArgumentException or InvalidDataException or EndOfStreamException)
        {
            return Reject(invalid);
        }
    }

    // The image and its parent are persisted in the same SaveChanges transaction.
    public static Guid? ReplaceImage(this ApplicationDbContext db, Guid? current, PostImage? next)
    {
        if (current.HasValue) db.PostImages.Remove(new PostImage { Id = current.Value });
        if (next != null) db.PostImages.Add(next);
        return next?.Id;
    }

    public static async Task<IActionResult> ServeAsync(this Controller controller, ApplicationDbContext db, Guid? id)
    {
        if (id == null) return controller.NotFound();
        var image = await db.PostImages.FindAsync(id.Value);
        if (image == null) return controller.NotFound();
        controller.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return controller.File(image.Content, "image/webp");
    }
}
