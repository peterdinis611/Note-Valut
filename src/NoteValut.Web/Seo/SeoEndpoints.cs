using System.Text;
using System.Xml.Linq;
namespace NoteValut.Web.Seo;

public static class SeoEndpoints
{
    private static readonly string[] PublicPaths = ["/", "/login", "/register"];

    public static void MapSeoEndpoints(this WebApplication app)
    {
        app.MapGet("/robots.txt", (HttpContext http, IConfiguration config) =>
        {
            var origin = SeoUrls.Origin(http, config);
            var body = new StringBuilder()
                .AppendLine("User-agent: *")
                .AppendLine("Disallow: /api/")
                .AppendLine("Disallow: /dashboard")
                .AppendLine("Disallow: /notes")
                .AppendLine("Disallow: /tasks")
                .AppendLine("Disallow: /calendar")
                .AppendLine("Disallow: /events")
                .AppendLine("Disallow: /trips")
                .AppendLine("Disallow: /databases")
                .AppendLine("Disallow: /trash")
                .AppendLine("Disallow: /templates")
                .AppendLine("Disallow: /diagrams")
                .AppendLine("Disallow: /widgets")
                .AppendLine("Disallow: /settings")
                .AppendLine("Disallow: /logs")
                .AppendLine("Disallow: /permissions")
                .AppendLine("Disallow: /tags")
                .AppendLine("Disallow: /folders")
                .AppendLine("Disallow: /onboarding")
                .AppendLine("Disallow: /read/")
                .AppendLine("Disallow: /locale/")
                .AppendLine("Disallow: /confirm-email")
                .AppendLine("Disallow: /401")
                .AppendLine("Disallow: /403")
                .AppendLine("Disallow: /500")
                .AppendLine("Disallow: /Error")
                .AppendLine("Disallow: /not-found")
                .AppendLine("Disallow: /register/check-email")
                .AppendLine($"Sitemap: {origin}/sitemap.xml")
                .ToString();
            return Results.Text(body, "text/plain; charset=utf-8");
        });

        app.MapGet("/sitemap.xml", (HttpContext http, IConfiguration config) =>
        {
            var origin = SeoUrls.Origin(http, config);
            XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
            XNamespace xhtml = "http://www.w3.org/1999/xhtml";
            var urlset = new XElement(ns + "urlset", new XAttribute(XNamespace.Xmlns + "xhtml", xhtml));

            foreach (var path in PublicPaths)
            {
                var sk = SeoUrls.Absolute(origin, path, "sk");
                var en = SeoUrls.Absolute(origin, path, "en");
                var fallback = SeoUrls.Absolute(origin, path);
                urlset.Add(UrlEntry(ns, xhtml, sk, sk, en, fallback));
                urlset.Add(UrlEntry(ns, xhtml, en, sk, en, fallback));
            }

            var xml = new XDocument(new XDeclaration("1.0", "utf-8", "yes"), urlset);
            return Results.Text(xml.ToString(), "application/xml; charset=utf-8");
        });
    }

    private static XElement UrlEntry(XNamespace ns, XNamespace xhtml, string loc, string sk, string en, string fallback) =>
        new(ns + "url",
            new XElement(ns + "loc", loc),
            Alternate(xhtml, "sk", sk),
            Alternate(xhtml, "en", en),
            Alternate(xhtml, "x-default", fallback));

    private static XElement Alternate(XNamespace xhtml, string lang, string href) =>
        new(xhtml + "link",
            new XAttribute("rel", "alternate"),
            new XAttribute("hreflang", lang),
            new XAttribute("href", href));
}
