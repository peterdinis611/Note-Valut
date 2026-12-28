using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace NoteValut.Logs;

public sealed class AppLogMiddleware(RequestDelegate next, IAppLogStore store)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (Skip(context.Request.Path))
        {
            await next(context);
            return;
        }

        var started = Stopwatch.GetTimestamp();
        try
        {
            await next(context);
            Write(context, started, null);
        }
        catch (Exception ex)
        {
            Write(context, started, ex);
            throw;
        }
    }

    private void Write(HttpContext context, long started, Exception? exception)
    {
        var status = exception is null ? context.Response.StatusCode : StatusCodes.Status500InternalServerError;
        var level = exception is not null || status >= 500 ? "Error" : status >= 400 ? "Warning" : "Information";
        var ms = (int)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        var path = context.Request.Path.Value ?? "/";
        var query = context.Request.QueryString.HasValue ? context.Request.QueryString.Value : null;
        store.Write(new AppLogEntry(
            0,
            DateTimeOffset.UtcNow,
            level,
            "NoteValut.Request",
            $"{context.Request.Method} {path}{query} {status} · {ms} ms",
            exception?.ToString(),
            context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? context.User.FindFirstValue("sub"),
            path,
            status,
            ms,
            context.Request.Method,
            query));
    }

    private static bool Skip(PathString path)
    {
        var value = path.Value ?? "";
        return value.Equals("/health", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("/_", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("/build/", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("/css/", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("/lib/", StringComparison.OrdinalIgnoreCase)
            || value.EndsWith(".css", StringComparison.OrdinalIgnoreCase)
            || value.EndsWith(".js", StringComparison.OrdinalIgnoreCase)
            || value.EndsWith(".map", StringComparison.OrdinalIgnoreCase)
            || value.EndsWith(".woff2", StringComparison.OrdinalIgnoreCase)
            || value.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
            || value.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)
            || value.EndsWith(".ico", StringComparison.OrdinalIgnoreCase);
    }
}
