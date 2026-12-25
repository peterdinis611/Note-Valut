namespace NoteValut.Web.Seo;

public static class SeoEndpoints
{
    public static void MapSeoEndpoints(this WebApplication app)
    {
        app.MapGet("/robots.txt", (HttpContext http, IConfiguration config) =>
            Results.Text(SeoDocuments.Robots(SeoUrls.Origin(http, config)), "text/plain; charset=utf-8"))
            .AllowAnonymous()
            .DisableRateLimiting();

        app.MapGet("/sitemap.xml", (HttpContext http, IConfiguration config) =>
            Results.Text(SeoDocuments.Sitemap(SeoUrls.Origin(http, config)), "application/xml; charset=utf-8"))
            .AllowAnonymous()
            .DisableRateLimiting();

        app.MapGet("/llms.txt", (HttpContext http, IConfiguration config) =>
            Results.Text(SeoDocuments.Llms(SeoUrls.Origin(http, config)), "text/plain; charset=utf-8"))
            .AllowAnonymous()
            .DisableRateLimiting();

        app.MapGet("/llms-full.txt", (HttpContext http, IConfiguration config) =>
            Results.Text(SeoDocuments.LlmsFull(SeoUrls.Origin(http, config)), "text/plain; charset=utf-8"))
            .AllowAnonymous()
            .DisableRateLimiting();
    }
}
