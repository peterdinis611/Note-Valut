namespace NoteValut.Web.Seo;

public static class SeoUrls
{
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

        return $"{http.Request.Scheme}://{http.Request.Host.Value}";
    }

    public static bool IsIndexable(string path)
    {
        var normalized = Normalize(path);
        return normalized is "/" or "/login" or "/register";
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
