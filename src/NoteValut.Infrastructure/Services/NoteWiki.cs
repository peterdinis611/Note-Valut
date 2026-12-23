using System.Net;
using System.Text.RegularExpressions;

namespace NoteValut.Infrastructure.Services;

internal static class NoteWiki
{
    private static readonly Regex WikiAnchor = new(
        @"<a\b[^>]*\bdata-type\s*=\s*[""']wiki[""'][^>]*>(.*?)</a>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex WikiSpan = new(
        @"<span\b[^>]*\bdata-type\s*=\s*[""']wiki[""'][^>]*>(.*?)</span>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex WikiText = new(
        @"\[\[([^\[\]]{1,80})\]\]",
        RegexOptions.Compiled);
    private static readonly Regex Tags = new("<[^>]+>", RegexOptions.Compiled);

    public static (string Html, IReadOnlyList<WikiHit> Hits) Rewrite(
        string html,
        Guid sourceId,
        IReadOnlyDictionary<string, (Guid Id, string Title)> pages)
    {
        var plain = Unwrap(html);
        var hits = new List<WikiHit>();
        var seen = new HashSet<Guid>();
        var rewritten = WikiText.Replace(plain, match =>
        {
            var label = WebUtility.HtmlDecode(match.Groups[1].Value).Trim();
            if (label.Length == 0)
            {
                return match.Value;
            }

            if (pages.TryGetValue(label, out var page))
            {
                if (page.Id != sourceId && seen.Add(page.Id))
                {
                    hits.Add(new WikiHit(page.Id, page.Title));
                }

                var title = WebUtility.HtmlEncode(page.Title);
                return $"<a data-type=\"wiki\" data-note-id=\"{page.Id:D}\" href=\"/notes/{page.Id:D}\">{title}</a>";
            }

            var safe = WebUtility.HtmlEncode(label);
            return $"<span data-type=\"wiki\" data-wiki=\"{safe}\">[[{safe}]]</span>";
        });

        return (rewritten, hits);
    }

    private static string Unwrap(string html)
    {
        var next = WikiAnchor.Replace(html, match => WrapLabel(match.Groups[1].Value));
        return WikiSpan.Replace(next, match =>
        {
            var inner = Tags.Replace(match.Groups[1].Value, "");
            var decoded = WebUtility.HtmlDecode(inner).Trim();
            if (decoded.StartsWith("[[", StringComparison.Ordinal) && decoded.EndsWith("]]", StringComparison.Ordinal))
            {
                return decoded;
            }

            return WrapLabel(inner);
        });
    }

    private static string WrapLabel(string inner)
    {
        var label = WebUtility.HtmlDecode(Tags.Replace(inner, "")).Trim();
        return label.Length == 0 ? "" : $"[[{label}]]";
    }
}

internal readonly record struct WikiHit(Guid TargetId, string Label);
