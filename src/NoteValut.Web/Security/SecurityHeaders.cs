namespace NoteValut.Web.Security;

public static class SecurityHeaders
{
    public const string ContentSecurityPolicy =
        "default-src 'self'; " +
        "base-uri 'self'; " +
        "form-action 'self'; " +
        "frame-ancestors 'none'; " +
        "object-src 'none'; " +
        "script-src 'self' 'unsafe-inline' 'wasm-unsafe-eval'; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
        "font-src 'self' https://fonts.gstatic.com data:; " +
        "img-src 'self' data: blob: https:; " +
        "media-src 'self' blob:; " +
        "connect-src 'self' blob: ws: wss:; " +
        "worker-src 'self' blob:; " +
        "frame-src 'self'";

    public static IApplicationBuilder UseNoteValutSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(async (http, next) =>
        {
            var headers = http.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers["Cross-Origin-Resource-Policy"] = "same-origin";
            headers["X-Permitted-Cross-Domain-Policies"] = "none";
            headers["Content-Security-Policy"] = ContentSecurityPolicy;
            headers["TDM-Reservation"] = "1";
            headers["Content-Signal"] = "search=yes, ai-input=no, ai-train=no";
            if (NoteValut.Web.Seo.SeoUrls.ShouldNoIndex(http.Request.Path.Value ?? "/"))
            {
                headers["X-Robots-Tag"] = "noindex, nofollow, noarchive, noai, noimageai";
            }
            headers.Remove("X-Powered-By");
            headers.Remove("Server");
            await next();
        });
}
