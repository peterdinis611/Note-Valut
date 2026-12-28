using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using NoteValut.Domain.Entities;
using NoteValut.Domain.Enums;

namespace NoteValut.Application.Common;

public static class NoteHtml
{
    private static readonly Regex Tag = SafeRegex.Create("<[^>]+>", RegexOptions.Compiled);
    private static readonly Regex Space = SafeRegex.Create(@"\s+", RegexOptions.Compiled);

    public static string FromBlocks(IEnumerable<NoteBlock> blocks)
    {
        var ordered = blocks.OrderBy(b => b.SortOrder).ToList();
        if (ordered.Count == 0)
        {
            return "<p></p>";
        }

        var html = new StringBuilder();
        var index = 0;
        while (index < ordered.Count)
        {
            var block = ordered[index];
            if (block.Kind == NoteBlockKind.Bullet)
            {
                html.Append("<ul>");
                while (index < ordered.Count && ordered[index].Kind == NoteBlockKind.Bullet)
                {
                    html.Append("<li><p>").Append(Encode(ordered[index].Text)).Append("</p></li>");
                    index++;
                }

                html.Append("</ul>");
                continue;
            }

            if (block.Kind == NoteBlockKind.Checklist)
            {
                html.Append("<ul data-type=\"taskList\">");
                while (index < ordered.Count && ordered[index].Kind == NoteBlockKind.Checklist)
                {
                    var item = ordered[index];
                    var checkedAttr = item.IsChecked ? "true" : "false";
                    html.Append("<li data-checked=\"").Append(checkedAttr).Append("\" data-type=\"taskItem\"><label><input type=\"checkbox\"");
                    if (item.IsChecked)
                    {
                        html.Append(" checked=\"checked\"");
                    }

                    html.Append("><span></span></label><div><p>").Append(Encode(item.Text)).Append("</p></div></li>");
                    index++;
                }

                html.Append("</ul>");
                continue;
            }

            if (block.Kind == NoteBlockKind.Heading)
            {
                html.Append("<h2>").Append(Encode(block.Text)).Append("</h2>");
            }
            else
            {
                html.Append("<p>").Append(Encode(block.Text)).Append("</p>");
            }

            index++;
        }

        return html.ToString();
    }

    public static string Resolve(string? content, IEnumerable<NoteBlock> blocks)
    {
        return string.IsNullOrWhiteSpace(content) ? FromBlocks(blocks) : content;
    }

    public static string PlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return "";
        }

        var spaced = SafeRegex.Replace(html, "</(p|h1|h2|h3|li|blockquote|div|td|th)>", " · ", RegexOptions.IgnoreCase);
        var text = Tag.Replace(spaced, " ");
        text = WebUtility.HtmlDecode(text);
        text = Space.Replace(text, " ").Trim();
        text = SafeRegex.Replace(text, @"(?:\s*·\s*)+", " · ");
        return text.Trim(' ', '·');
    }

    public static string? Preview(string? html, string? fallback = null, int max = 140)
    {
        var text = PlainText(html);
        if (string.IsNullOrWhiteSpace(text))
        {
            text = fallback?.Trim() ?? "";
        }

        if (text.Length == 0)
        {
            return null;
        }

        return text.Length <= max ? text : text[..max].TrimEnd() + "…";
    }

    private static string Encode(string? value) => WebUtility.HtmlEncode(value ?? "");
}
