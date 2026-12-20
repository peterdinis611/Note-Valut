using Ganss.Xss;

namespace NoteValut.Infrastructure.Services;

internal static class NoteHtmlSanitizer
{
    private static readonly HtmlSanitizer Sanitizer = Create();

    public static string Clean(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return "<p></p>";
        }

        var clean = Sanitizer.Sanitize(html).Trim();
        clean = RestrictImages(clean);
        return string.IsNullOrWhiteSpace(clean) ? "<p></p>" : clean;
    }

    private static HtmlSanitizer Create()
    {
        var sanitizer = new HtmlSanitizer();
        sanitizer.AllowedTags.Clear();
        foreach (var tag in new[]
                 {
                     "p", "br", "h1", "h2", "h3", "ul", "ol", "li", "blockquote", "pre", "code",
                     "strong", "em", "u", "s", "a", "hr", "mark", "label", "input", "div", "span",
                     "table", "thead", "tbody", "tr", "th", "td", "colgroup", "col", "img", "sub", "sup"
                 })
        {
            sanitizer.AllowedTags.Add(tag);
        }

        sanitizer.AllowedAttributes.Clear();
        sanitizer.AllowedAttributes.Add("href");
        sanitizer.AllowedAttributes.Add("target");
        sanitizer.AllowedAttributes.Add("rel");
        sanitizer.AllowedAttributes.Add("class");
        sanitizer.AllowedAttributes.Add("data-type");
        sanitizer.AllowedAttributes.Add("data-checked");
        sanitizer.AllowedAttributes.Add("data-color");
        sanitizer.AllowedAttributes.Add("type");
        sanitizer.AllowedAttributes.Add("checked");
        sanitizer.AllowedAttributes.Add("disabled");
        sanitizer.AllowedAttributes.Add("style");
        sanitizer.AllowedAttributes.Add("src");
        sanitizer.AllowedAttributes.Add("alt");
        sanitizer.AllowedAttributes.Add("title");
        sanitizer.AllowedAttributes.Add("width");
        sanitizer.AllowedAttributes.Add("height");
        sanitizer.AllowedAttributes.Add("colspan");
        sanitizer.AllowedAttributes.Add("rowspan");
        sanitizer.AllowedAttributes.Add("colwidth");

        sanitizer.AllowedCssProperties.Clear();
        sanitizer.AllowedCssProperties.Add("color");
        sanitizer.AllowedCssProperties.Add("background-color");
        sanitizer.AllowedCssProperties.Add("text-align");
        sanitizer.AllowedCssProperties.Add("font-size");
        sanitizer.AllowedCssProperties.Add("width");
        sanitizer.AllowedCssProperties.Add("height");
        sanitizer.AllowedCssProperties.Add("min-width");

        sanitizer.AllowedSchemes.Clear();
        sanitizer.AllowedSchemes.Add("http");
        sanitizer.AllowedSchemes.Add("https");
        sanitizer.AllowedSchemes.Add("mailto");

        sanitizer.KeepChildNodes = true;
        return sanitizer;
    }

    private static string RestrictImages(string html)
    {
        return System.Text.RegularExpressions.Regex.Replace(
            html,
            "(<img\\b[^>]*?\\bsrc\\s*=\\s*[\"'])([^\"']+)([\"'])",
            match =>
            {
                var src = match.Groups[2].Value.Trim();
                var ok = src.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                         || src.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                         || System.Text.RegularExpressions.Regex.IsMatch(src, "^/api/files/[0-9a-fA-F-]{36}$");
                return ok ? match.Value : match.Groups[1].Value + match.Groups[3].Value;
            },
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }
}
