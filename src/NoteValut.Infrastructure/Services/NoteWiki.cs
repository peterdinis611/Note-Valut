using System.Net;
using System.Text.RegularExpressions;
using NoteValut.Application.Common;

namespace NoteValut.Infrastructure.Services;

internal static class NoteWiki
{
    private static readonly Regex WikiAnchor = SafeRegex.Create(
        @"<a\b[^>]*\bdata-type\s*=\s*[""']wiki[""'][^>]*>(.*?)</a>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex WikiSpan = new(
        @"<span\b[^>]*\bdata-type\s*=\s*[""']wiki[""'][^>]*>(.*?)</span>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex WikiText = new(
        @"\[\[([^\[\]]{1,80})\]\]",
        RegexOptions.Compiled);
    private static readonly Regex Tags = new("<[^>]+>", RegexOptions.Compiled);
    private static readonly Regex NoteId = new(
        @"\bdata-note-id\s*=\s*[""']([0-9a-fA-F-]{36})[""']",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static (string Html, IReadOnlyList<WikiHit> Hits) Rewrite(
        string html,
        Guid sourceId,
        IReadOnlyDictionary<string, (Guid Id, string Title)> pages)
    {
        var byId = pages.Values
            .GroupBy(page => page.Id)
            .ToDictionary(group => group.Key, group => group.First());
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

            if (TryResolve(label, pages, byId, out var page))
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

    public static string AppendLink(string? html, Guid targetId, string title)
    {
        var link = $"<a data-type=\"wiki\" data-note-id=\"{targetId:D}\" href=\"/notes/{targetId:D}\">{WebUtility.HtmlEncode(title)}</a>";
        var body = string.IsNullOrWhiteSpace(html) ? "" : html.Trim();
        return body.Length == 0 ? $"<p>{link}</p>" : $"{body}<p>{link}</p>";
    }

    public static string RemoveLink(string? html, Guid targetId, string title, bool titlePointsHere)
    {
        var body = html ?? "";
        var id = targetId.ToString("D");
        body = SafeRegex.Replace(
            body,
            $@"<a\b[^>]*\bdata-note-id\s*=\s*[""']{Regex.Escape(id)}[""'][^>]*>.*?</a>",
            "",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        body = body.Replace($"[[#{id}]]", "", StringComparison.OrdinalIgnoreCase);
        if (titlePointsHere && title.Length > 0)
        {
            body = SafeRegex.Replace(body, $@"\[\[{Regex.Escape(title)}\]\]", "", RegexOptions.IgnoreCase);
        }

        body = SafeRegex.Replace(body, @"<p>\s*</p>", "", RegexOptions.IgnoreCase);
        return body;
    }

    private static bool TryResolve(
        string label,
        IReadOnlyDictionary<string, (Guid Id, string Title)> pages,
        IReadOnlyDictionary<Guid, (Guid Id, string Title)> byId,
        out (Guid Id, string Title) page)
    {
        if (label.StartsWith('#') && Guid.TryParse(label[1..], out var id) && byId.TryGetValue(id, out page))
        {
            return true;
        }

        return pages.TryGetValue(label, out page);
    }

    private static string Unwrap(string html)
    {
        var next = WikiAnchor.Replace(html, match =>
        {
            var id = NoteId.Match(match.Value);
            return id.Success && Guid.TryParse(id.Groups[1].Value, out var noteId)
                ? $"[[#{noteId:D}]]"
                : WrapLabel(match.Groups[1].Value);
        });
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
