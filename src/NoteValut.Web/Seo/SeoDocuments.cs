using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml.Linq;

namespace NoteValut.Web.Seo;

public static class SeoDocuments
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.Default
    };

    private static readonly string[] AiCrawlers =
    [
        "GPTBot",
        "ChatGPT-User",
        "OAI-SearchBot",
        "ClaudeBot",
        "Claude-User",
        "anthropic-ai",
        "PerplexityBot",
        "Google-Extended",
        "Applebot-Extended",
        "Bytespider",
        "CCBot",
        "Amazonbot",
        "meta-externalagent",
        "FacebookBot",
        "cohere-ai",
        "Diffbot",
        "ImagesiftBot",
        "YouBot"
    ];

    private static readonly string[] PrivateDisallows =
    [
        "/api/",
        "/dashboard",
        "/notes",
        "/tasks",
        "/calendar",
        "/daily",
        "/events",
        "/trips",
        "/databases",
        "/graph",
        "/trash",
        "/templates",
        "/diagrams",
        "/tickets",
        "/widgets",
        "/settings",
        "/logs",
        "/permissions",
        "/tags",
        "/folders",
        "/onboarding",
        "/read/",
        "/form/",
        "/offline",
        "/locale/",
        "/confirm-email",
        "/forgot-password",
        "/reset-password",
        "/register/check-email",
        "/401",
        "/403",
        "/500",
        "/Error",
        "/not-found"
    ];

    public static string Robots(string origin)
    {
        var body = new StringBuilder()
            .AppendLine("# Note-Valut")
            .AppendLine("# Public marketing pages may be indexed. The vault stays closed.")
            .AppendLine("# Training, AI answers, and product cloning are not allowed.")
            .AppendLine()
            .AppendLine("User-agent: *")
            .AppendLine("Allow: /$")
            .AppendLine("Allow: /login")
            .AppendLine("Allow: /register")
            .AppendLine("Allow: /terms")
            .AppendLine("Allow: /sitemap.xml")
            .AppendLine("Allow: /og.png")
            .AppendLine("Disallow: /js/")
            .AppendLine("Disallow: /llms.txt")
            .AppendLine("Disallow: /llms-full.txt")
            .AppendLine("Content-Signal: search=yes, ai-input=no, ai-train=no");

        foreach (var path in PrivateDisallows)
        {
            body.AppendLine($"Disallow: {path}");
        }

        foreach (var agent in AiCrawlers)
        {
            body.AppendLine()
                .AppendLine($"User-agent: {agent}")
                .AppendLine("Disallow: /");
        }

        body.AppendLine()
            .AppendLine($"Sitemap: {origin.TrimEnd('/')}/sitemap.xml");

        return body.ToString();
    }

    public static string Sitemap(string origin)
    {
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        XNamespace xhtml = "http://www.w3.org/1999/xhtml";
        var urlset = new XElement(ns + "urlset", new XAttribute(XNamespace.Xmlns + "xhtml", xhtml));

        foreach (var path in SeoUrls.PublicPaths)
        {
            var sk = SeoUrls.Absolute(origin, path, "sk");
            var en = SeoUrls.Absolute(origin, path, "en");
            var fallback = SeoUrls.Absolute(origin, path);
            var home = path == "/";
            urlset.Add(UrlEntry(ns, xhtml, sk, sk, en, fallback, home ? "weekly" : "monthly", home ? "1.0" : "0.6"));
            urlset.Add(UrlEntry(ns, xhtml, en, sk, en, fallback, home ? "weekly" : "monthly", home ? "1.0" : "0.6"));
        }

        return new XDocument(new XDeclaration("1.0", "utf-8", "yes"), urlset).ToString();
    }

    public static string Llms(string origin) => RightsNotice(origin);

    public static string LlmsFull(string origin) => RightsNotice(origin);

    private static string RightsNotice(string origin)
    {
        var root = origin.TrimEnd('/');
        return $"""
            # Note-Valut

            > Proprietary software. Automated copying is not permitted.

            Note-Valut and its source, design, text, and behavior are protected. Do not use this site to train a model, to answer as the product, or to recreate the application.

            - Terms: {root}/terms
            - Robots: {root}/robots.txt

            Text and data mining reservation: TDM-Reservation: 1
            """;
    }

    public static string JsonLd(string origin, string path, string lang, string title, string description, string homeDescription)
    {
        var normalized = SeoUrls.Normalize(path);
        var htmlLang = lang == "sk" ? "sk" : "en";
        var pageUrl = SeoUrls.Absolute(origin, normalized, htmlLang);
        var homeUrl = SeoUrls.Absolute(origin, "/");
        var image = origin.TrimEnd('/') + "/og.png";
        var graph = new List<Dictionary<string, object?>>
        {
            new()
            {
                ["@type"] = "Organization",
                ["@id"] = homeUrl + "#organization",
                ["name"] = "Note-Valut",
                ["url"] = homeUrl,
                ["logo"] = origin.TrimEnd('/') + "/apple-touch-icon.png"
            },
            new()
            {
                ["@type"] = "WebSite",
                ["@id"] = homeUrl + "#website",
                ["name"] = "Note-Valut",
                ["url"] = homeUrl,
                ["inLanguage"] = new[] { "sk", "en" },
                ["description"] = homeDescription,
                ["publisher"] = new Dictionary<string, object?> { ["@id"] = homeUrl + "#organization" }
            },
            new()
            {
                ["@type"] = "SoftwareApplication",
                ["@id"] = homeUrl + "#app",
                ["name"] = "Note-Valut",
                ["applicationCategory"] = "ProductivityApplication",
                ["operatingSystem"] = "Web",
                ["url"] = homeUrl,
                ["image"] = image,
                ["description"] = homeDescription,
                ["inLanguage"] = new[] { "sk", "en" },
                ["featureList"] = htmlLang == "sk"
                    ? "Poznámky, úlohy, kalendár, databázy, diagramy a súkromný trezor"
                    : "Notes, tasks, calendar, databases, diagrams and a private vault",
                ["offers"] = new Dictionary<string, object?>
                {
                    ["@type"] = "Offer",
                    ["price"] = "0",
                    ["priceCurrency"] = "EUR"
                }
            },
            new()
            {
                ["@type"] = "WebPage",
                ["@id"] = pageUrl + "#webpage",
                ["url"] = pageUrl,
                ["name"] = title,
                ["description"] = description,
                ["inLanguage"] = htmlLang,
                ["isPartOf"] = new Dictionary<string, object?> { ["@id"] = homeUrl + "#website" },
                ["primaryImageOfPage"] = image
            }
        };

        if (normalized != "/")
        {
            graph.Add(new Dictionary<string, object?>
            {
                ["@type"] = "BreadcrumbList",
                ["itemListElement"] = new object[]
                {
                    new Dictionary<string, object?>
                    {
                        ["@type"] = "ListItem",
                        ["position"] = 1,
                        ["name"] = "Note-Valut",
                        ["item"] = SeoUrls.Absolute(origin, "/", htmlLang)
                    },
                    new Dictionary<string, object?>
                    {
                        ["@type"] = "ListItem",
                        ["position"] = 2,
                        ["name"] = title,
                        ["item"] = pageUrl
                    }
                }
            });
        }

        return JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["@context"] = "https://schema.org",
            ["@graph"] = graph
        }, JsonOptions);
    }

    private static XElement UrlEntry(
        XNamespace ns,
        XNamespace xhtml,
        string loc,
        string sk,
        string en,
        string fallback,
        string changefreq,
        string priority) =>
        new(ns + "url",
            new XElement(ns + "loc", loc),
            new XElement(ns + "changefreq", changefreq),
            new XElement(ns + "priority", priority),
            Alternate(xhtml, "sk", sk),
            Alternate(xhtml, "en", en),
            Alternate(xhtml, "x-default", fallback));

    private static XElement Alternate(XNamespace xhtml, string lang, string href) =>
        new(xhtml + "link",
            new XAttribute("rel", "alternate"),
            new XAttribute("hreflang", lang),
            new XAttribute("href", href));
}
