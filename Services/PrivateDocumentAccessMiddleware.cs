namespace ISKOTrack.Services;

public class PrivateDocumentAccessMiddleware
{
    private readonly RequestDelegate _next;

    public PrivateDocumentAccessMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        // Normalize encoded separators, duplicate slashes, and dot segments
        // before the static-file middleware receives the request.
        for (var i = 0; i < 3; i++)
        {
            var decoded = Uri.UnescapeDataString(path);
            if (decoded == path) break;
            path = decoded;
        }
        var segments = new List<string>();
        foreach (var segment in path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == ".") continue;
            if (segment == "..")
            {
                if (segments.Count > 0) segments.RemoveAt(segments.Count - 1);
                continue;
            }
            segments.Add(segment);
        }

        if (segments.Count >= 2 &&
            string.Equals(segments[0], "uploads", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(segments[1], "application-documents", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await _next(context);
    }
}
