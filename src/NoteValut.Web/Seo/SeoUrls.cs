namespace NoteValut.Web.Seo;

public static class SeoUrls
{
    public static readonly string[] PublicPaths = ["/", "/login", "/register", "/terms"];

    public static readonly string[] DiscoveryPaths =
    [
        "/robots.txt",
        "/sitemap.xml",
        "/health",
        "/og.png"
    ];

    public static string Origin(HttpContext? http, IConfiguration config)
    {
        var configured = config["Email:PublicBaseUrl"]?.Trim().TrimEnd('/');
        if (Uri.TryCreate(configured, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return uri.GetLeftPart(UriPartial.Authority);
        }

        if (http is null)
        {
            return "";
        }

        var host = http.Request.Host.Host;
        if (host is "localhost" or "127.0.0.1" or "::1")
        {
            return $"{http.Request.Scheme}://{http.Request.Host.Value}";
        }

        return "";
    }

    public static bool IsIndexable(string path) => PublicPaths.Contains(Normalize(path));

    public static bool ShouldNoIndex(string path)
    {
        var normalized = Normalize(path);
        if (IsIndexable(normalized) || DiscoveryPaths.Contains(normalized))
        {
            return false;
        }

        if (normalized.StartsWith("/_framework", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("/_content", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("/css/", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("/js/", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("/build/", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("/lib/", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var extension = Path.GetExtension(normalized);
        return string.IsNullOrEmpty(extension)
            || extension.Equals(".html", StringComparison.OrdinalIgnoreCase);
    }

    public static string Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "/";
        }

        var value = path.Trim();
        if (!value.StartsWith('/'))
        {
            value = "/" + value;
        }

        if (value.Length > 1)
        {
            value = value.TrimEnd('/');
        }

        return value;
    }

    public static string Absolute(string origin, string path, string? lang = null)
    {
        var normalized = Normalize(path);
        var url = origin.TrimEnd('/') + normalized;
        if (lang is "sk" or "en")
        {
            url += "?lang=" + lang;
        }

        return url;
    }
}
