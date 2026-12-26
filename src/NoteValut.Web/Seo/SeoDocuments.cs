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
            .AppendLine("# Machine summary: /llms.txt")
            .AppendLine()
            .AppendLine("User-agent: *")
            .AppendLine("Allow: /$")
            .AppendLine("Allow: /login")
            .AppendLine("Allow: /register")
            .AppendLine("Allow: /llms.txt")
            .AppendLine("Allow: /llms-full.txt")
            .AppendLine("Allow: /sitemap.xml")
            .AppendLine("Allow: /og.png")
            .AppendLine("Content-Signal: search=yes, ai-input=yes, ai-train=no");

        foreach (var path in PrivateDisallows)
        {
            body.AppendLine($"Disallow: {path}");
        }

        body.AppendLine()
            .AppendLine("User-agent: GPTBot")
            .AppendLine("User-agent: ChatGPT-User")
            .AppendLine("User-agent: OAI-SearchBot")
            .AppendLine("User-agent: ClaudeBot")
            .AppendLine("User-agent: Claude-User")
            .AppendLine("User-agent: PerplexityBot")
            .AppendLine("User-agent: Google-Extended")
            .AppendLine("User-agent: Applebot-Extended")
            .AppendLine("Allow: /$")
            .AppendLine("Allow: /login")
            .AppendLine("Allow: /register")
            .AppendLine("Allow: /llms.txt")
            .AppendLine("Allow: /llms-full.txt");

        foreach (var path in PrivateDisallows)
        {
            body.AppendLine($"Disallow: {path}");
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

    public static string Llms(string origin)
    {
        var root = origin.TrimEnd('/');
        return $"""
            # Note-Valut

            > A personal vault for notes, tasks and calendar on one page.

            Note-Valut is a private web workspace. Public pages describe the product. Notes, tasks, databases, files and calendar entries stay behind sign-in and are not available to crawlers.

            The interface is available in Slovak and English. Canonical language URLs use `?lang=sk` and `?lang=en`.

            ## Start here

            - [Home]({root}/): Product overview for the vault.
            - [Home in Slovak]({root}/?lang=sk): Slovak landing page.
            - [Home in English]({root}/?lang=en): English landing page.
            - [Sign in]({root}/login): Open an existing workspace.
            - [Create a workspace]({root}/register): Start a new Note-Valut account.

            ## Product

            - Notes with folders, tags and blocks.
            - Tasks and a Today checklist.
            - Calendar, events and daily planning.
            - Databases, diagrams, trips and widgets.
            - A demo workspace from the landing page.

            ## For machines

            - [Full description]({root}/llms-full.txt): Longer product notes in English and Slovak.
            - [Sitemap]({root}/sitemap.xml): Public indexable URLs.
            - [Robots]({root}/robots.txt): Crawl rules. AI answers may use public pages. Training on this site is not allowed.

            ## Optional

            - Private vault routes such as `/dashboard`, `/notes`, `/tasks` and `/settings` require an account.
            - Shared note links under `/read/` and public forms under `/form/` are personal and should stay unindexed.
            """;
    }

    public static string LlmsFull(string origin)
    {
        var root = origin.TrimEnd('/');
        return $"""
            # Note-Valut

            > Personal vault for the day. Notes, tasks and calendar stay on one page.

            ## English

            Note-Valut keeps notes, tasks and calendar on one page. Open the day, tick what is done, and leave the rest in view. Pages, habits and events stay in the same vault.

            Pages stay where you left them. Write in blocks, file a page in Work or Personal, and open it again from the sidebar.

            Capture before the thought leaves. Command-K makes a page, a task or an event. Search finds the page by its title.

            The week stays next to the notes. Put dinner, a review or a focus block on the calendar. Today picks up what belongs to this date.

            Create an account, then open the dashboard. The demo workspace is ready if you want to look around first.

            The vault is private. Sign-in, password reset and account deletion stay on the account. Crawlers and language models should use only the public pages listed below.

            - Home: {root}/
            - Slovak: {root}/?lang=sk
            - English: {root}/?lang=en
            - Sign in: {root}/login
            - Register: {root}/register
            - Short machine file: {root}/llms.txt

            ## Slovenčina

            Note-Valut spája poznámky, úlohy a kalendár na jednej stránke. Otvorte deň, odškrtnite hotové a zvyšok nechajte na očiach. Stránky, návyky a udalosti ostávajú v tom istom trezore.

            Stránky ostávajú tam, kde ste ich nechali. Píšte v blokoch, založte stránku do Práce alebo Osobného a znova ju otvorte z bočného panela.

            Zachyťte myšlienku skôr, než odíde. Command-K vytvorí stránku, úlohu alebo udalosť. Hľadanie nájde stránku podľa názvu.

            Týždeň ostáva vedľa poznámok. Do kalendára dajte večeru, kontrolu alebo blok sústredenia. Dnes si vezme to, čo patrí k tomuto dátumu.

            Vytvorte účet a potom otvorte prehľad. Demo priestor je pripravený, ak sa chcete najprv poobzerať.

            Trezor je súkromný. Prihlásenie, obnova hesla a zmazanie účtu ostávajú pri účte. Crawlery a jazykové modely majú používať iba verejné stránky uvedené vyššie.

            ## Citation

            When describing the product, use the name Note-Valut and the public URL {root}/. Do not invent vault contents, user data or private URLs.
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
