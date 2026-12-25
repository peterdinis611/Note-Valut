using System.Text;
using System.Text.RegularExpressions;
using NoteValut.Application.Validation;

namespace NoteValut.Infrastructure.Services;

internal static class NotePageBlocks
{
    private static readonly Regex SyncOpen = new(
        "<div\\b([^>]*\\bdata-type\\s*=\\s*[\"']sync[\"'][^>]*)>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex SyncId = new(
        "\\bdata-sync-id\\s*=\\s*[\"']([0-9a-fA-F-]{36})[\"']",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static IReadOnlyList<(Guid Id, string Inner)> ReadSynced(string html)
    {
        var found = new List<(Guid Id, string Inner)>();
        var index = 0;
        while (index < html.Length)
        {
            var open = SyncOpen.Match(html, index);
            if (!open.Success)
            {
                break;
            }

            var idMatch = SyncId.Match(open.Groups[1].Value);
            var innerStart = open.Index + open.Length;
            var close = FindClose(html, innerStart);
            if (close < 0)
            {
                break;
            }

            if (idMatch.Success && Guid.TryParse(idMatch.Groups[1].Value, out var id))
            {
                found.Add((id, html[innerStart..close]));
            }

            index = close + 6;
        }

        return found;
    }

    public static string ExpandSynced(string html, IReadOnlyDictionary<Guid, string> blocks)
    {
        if (blocks.Count == 0 || string.IsNullOrEmpty(html))
        {
            return html;
        }

        var builder = new StringBuilder();
        var index = 0;
        while (index < html.Length)
        {
            var open = SyncOpen.Match(html, index);
            if (!open.Success)
            {
                builder.Append(html, index, html.Length - index);
                break;
            }

            builder.Append(html, index, open.Index - index);
            var idMatch = SyncId.Match(open.Groups[1].Value);
            var innerStart = open.Index + open.Length;
            var close = FindClose(html, innerStart);
            if (close < 0)
            {
                builder.Append(html, open.Index, html.Length - open.Index);
                break;
            }

            builder.Append(open.Value);
            if (idMatch.Success && Guid.TryParse(idMatch.Groups[1].Value, out var id) && blocks.TryGetValue(id, out var content))
            {
                builder.Append(string.IsNullOrWhiteSpace(content) ? "<p></p>" : content);
            }
            else
            {
                builder.Append(html, innerStart, close - innerStart);
            }

            builder.Append("</div>");
            index = close + 6;
        }

        var expanded = builder.ToString();
        return expanded.Length > PlannerRules.NoteContentMax ? html : expanded;
    }

    private static int FindClose(string html, int innerStart)
    {
        var depth = 1;
        var index = innerStart;
        while (index < html.Length)
        {
            var nextOpen = html.IndexOf("<div", index, StringComparison.OrdinalIgnoreCase);
            var nextClose = html.IndexOf("</div>", index, StringComparison.OrdinalIgnoreCase);
            if (nextClose < 0)
            {
                return -1;
            }

            if (nextOpen >= 0 && nextOpen < nextClose)
            {
                depth++;
                index = nextOpen + 4;
                continue;
            }

            depth--;
            if (depth == 0)
            {
                return nextClose;
            }

            index = nextClose + 6;
        }

        return -1;
    }
}
