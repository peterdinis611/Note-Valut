using System.Security.Claims;
using NoteValut.Application.Abstractions;

namespace NoteValut.Web.Auth;

public static class PageAccessMiddleware
{
    public static IApplicationBuilder UsePageAccess(this IApplicationBuilder app) =>
        app.Use(async (http, next) =>
        {
            if (http.User.Identity?.IsAuthenticated == true)
            {
                var userId = http.User.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? http.User.FindFirstValue("sub");
                if (!string.IsNullOrWhiteSpace(userId))
                {
                    var access = http.RequestServices.GetRequiredService<IPageAccessService>();
                    var path = http.Request.Path.Value ?? "/";
                    if (!await access.CanAccessPathAsync(userId, path))
                    {
                        if (http.Request.Path.StartsWithSegments("/api"))
                        {
                            http.Response.StatusCode = StatusCodes.Status403Forbidden;
                            await http.Response.WriteAsJsonAsync(new { error = "This page is closed to you.", errors = new[] { "This page is closed to you." } });
                            return;
                        }

                        var nextPath = path + http.Request.QueryString;
                        http.Response.Redirect("/403?from=" + Uri.EscapeDataString(nextPath));
                        return;
                    }
                }
            }

            await next();
        });
}
