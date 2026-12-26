using System.Text.RegularExpressions;
using Ganss.Xss;

namespace NoteValut.Infrastructure.Services;

internal static class NoteHtmlSanitizer
{
    private static readonly HtmlSanitizer Sanitizer = Create();
    private static readonly Regex ClassAttr = new(
        "\\sclass\\s*=\\s*([\"'])(.*?)\\1",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex SafeClass = new(
        "^(language-[a-z0-9_+-]+|hljs(-[a-z0-9_-]+)?)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static string Clean(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return "<p></p>";
        }

        var clean = Sanitizer.Sanitize(html).Trim();
        clean = RestrictClasses(clean);
        clean = RestrictImages(clean);
        clean = RestrictMedia(clean);
        clean = RestoreWikiLinks(clean);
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
                     "table", "thead", "tbody", "tr", "th", "td", "colgroup", "col", "img", "sub", "sup",
                     "aside", "details", "summary", "video", "audio", "source", "iframe"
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
        sanitizer.AllowedAttributes.Add("data-note-id");
        sanitizer.AllowedAttributes.Add("data-wiki");
        sanitizer.AllowedAttributes.Add("data-tone");
        sanitizer.AllowedAttributes.Add("data-open");
        sanitizer.AllowedAttributes.Add("open");
        sanitizer.AllowedAttributes.Add("data-cols");
        sanitizer.AllowedAttributes.Add("data-database-id");
        sanitizer.AllowedAttributes.Add("data-filter");
        sanitizer.AllowedAttributes.Add("data-view");
        sanitizer.AllowedAttributes.Add("data-sync-id");
        sanitizer.AllowedAttributes.Add("data-block-id");
        sanitizer.AllowedAttributes.Add("data-bookmark-title");
        sanitizer.AllowedAttributes.Add("data-bookmark-desc");
        sanitizer.AllowedAttributes.Add("data-kind");
        sanitizer.AllowedAttributes.Add("data-file-id");
        sanitizer.AllowedAttributes.Add("controls");
        sanitizer.AllowedAttributes.Add("preload");
        sanitizer.AllowedAttributes.Add("playsinline");

        sanitizer.AllowedCssProperties.Clear();
        sanitizer.AllowedCssProperties.Add("color");
        sanitizer.AllowedCssProperties.Add("background-color");
        sanitizer.AllowedCssProperties.Add("text-align");
        sanitizer.AllowedCssProperties.Add("font-size");
        sanitizer.AllowedCssProperties.Add("width");
        sanitizer.AllowedCssProperties.Add("height");
        sanitizer.AllowedCssProperties.Add("min-width");

        sanitizer.AllowedSchemes.Clear();
        sanitizer.AllowedSchemes.Add("https");
        sanitizer.AllowedSchemes.Add("mailto");

        sanitizer.KeepChildNodes = true;
        return sanitizer;
    }

    private static string RestrictClasses(string html) =>
        ClassAttr.Replace(html, match =>
        {
            var kept = match.Groups[2].Value
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(token => SafeClass.IsMatch(token))
                .ToArray();
            return kept.Length == 0 ? "" : " class=\"" + string.Join(' ', kept) + "\"";
        });

    private static string RestoreWikiLinks(string html) =>
        Regex.Replace(
            html,
            "(<a\\b[^>]*\\bdata-note-id\\s*=\\s*[\"'])([0-9a-fA-F-]{36})([\"'][^>]*>)",
            match =>
            {
                var id = match.Groups[2].Value;
                var tag = match.Value;
                if (Regex.IsMatch(tag, "\\bhref\\s*=", RegexOptions.IgnoreCase))
                {
                    return Regex.Replace(
                        tag,
                        "\\bhref\\s*=\\s*([\"']).*?\\1",
                        $"href=\"/notes/{id}\"",
                        RegexOptions.IgnoreCase);
                }

                return tag.Insert(2, $" href=\"/notes/{id}\"");
            },
            RegexOptions.IgnoreCase);

    private static string RestrictImages(string html)
    {
        return Regex.Replace(
            html,
            "(<img\\b[^>]*?\\bsrc\\s*=\\s*[\"'])([^\"']+)([\"'])",
            match =>
            {
                var src = match.Groups[2].Value.Trim();
                var ok = src.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                         || Regex.IsMatch(src, "^/api/files/[0-9a-fA-F-]{36}$");
                return ok ? match.Value : match.Groups[1].Value + match.Groups[3].Value;
            },
            RegexOptions.IgnoreCase);
    }

    private static string RestrictMedia(string html)
    {
        return Regex.Replace(
            html,
            "(<(?:video|audio|source|iframe)\\b[^>]*?\\bsrc\\s*=\\s*[\"'])([^\"']+)([\"'])",
            match =>
            {
                var src = match.Groups[2].Value.Trim();
                var ok = Regex.IsMatch(src, "^/api/(?:files|vault-files|task-files)/[0-9a-fA-F-]{36}$");
                return ok ? match.Value : match.Groups[1].Value + match.Groups[3].Value;
            },
            RegexOptions.IgnoreCase);
    }
}
