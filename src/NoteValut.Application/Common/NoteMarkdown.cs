using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace NoteValut.Application.Common;

public static class NoteMarkdown
{
    private static readonly Regex Heading = SafeRegex.Create(@"^(#{1,3})\s+(.+)$", RegexOptions.Compiled);
    private static readonly Regex Bullet = SafeRegex.Create(@"^\s*[-*+]\s+(.+)$", RegexOptions.Compiled);
    private static readonly Regex Ordered = SafeRegex.Create(@"^\s*\d+[.)]\s+(.+)$", RegexOptions.Compiled);
    private static readonly Regex Quote = SafeRegex.Create(@"^\s*>\s?(.*)$", RegexOptions.Compiled);
    private static readonly Regex Fence = SafeRegex.Create(@"^```([\w+-]*)\s*$", RegexOptions.Compiled);
    private static readonly Regex Rule = SafeRegex.Create(@"^\s*(?:-{3,}|\*{3,}|_{3,})\s*$", RegexOptions.Compiled);
    private static readonly Regex Link = SafeRegex.Create(@"\[([^\]]+)\]\((https://[^)\s]+)\)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Bold = SafeRegex.Create(@"\*\*(.+?)\*\*|__(.+?)__", RegexOptions.Compiled);
    private static readonly Regex Italic = SafeRegex.Create(@"(?<!\*)\*(?!\*)(.+?)(?<!\*)\*(?!\*)|(?<!_)_(?!_)(.+?)(?<!_)_(?!_)", RegexOptions.Compiled);
    private static readonly Regex Code = SafeRegex.Create(@"`([^`]+)`", RegexOptions.Compiled);
    private static readonly Regex Wiki = SafeRegex.Create(@"\[\[([^\[\]]{1,80})\]\]", RegexOptions.Compiled);
    private static readonly Regex Todo = SafeRegex.Create(@"^\s*[-*+]\s+\[([ xX])\]\s+(.+)$", RegexOptions.Compiled);
    private static readonly Regex Tags = SafeRegex.Create("<[^>]+>", RegexOptions.Compiled);
    private static readonly Regex WikiAnchor = SafeRegex.Create(
        @"<a\b[^>]*\bdata-type\s*=\s*[""']wiki[""'][^>]*>(.*?)</a>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    public static string TitleFrom(string fileName, string markdown)
    {
        foreach (var line in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            var match = Heading.Match(line.Trim());
            if (match.Success)
            {
                return TrimTitle(Plain(match.Groups[2].Value));
            }
        }

        var name = Path.GetFileNameWithoutExtension(fileName).Trim();
        return TrimTitle(string.IsNullOrWhiteSpace(name) ? "Markdown" : name);
    }

    public static string ToHtml(string? markdown)
    {
        var source = (markdown ?? "").Replace("\r\n", "\n");
        var lines = source.Split('\n');
        var html = new StringBuilder();
        var index = 0;
        while (index < lines.Length)
        {
            var line = lines[index];
            if (string.IsNullOrWhiteSpace(line))
            {
                index++;
                continue;
            }

            var fence = Fence.Match(line);
            if (fence.Success)
            {
                var body = new StringBuilder();
                index++;
                while (index < lines.Length && !Fence.IsMatch(lines[index]))
                {
                    if (body.Length > 0) body.Append('\n');
                    body.Append(lines[index]);
                    index++;
                }

                if (index < lines.Length) index++;
                html.Append("<pre><code>").Append(WebUtility.HtmlEncode(body.ToString())).Append("</code></pre>");
                continue;
            }

            if (Rule.IsMatch(line))
            {
                html.Append("<hr>");
                index++;
                continue;
            }

            var heading = Heading.Match(line.Trim());
            if (heading.Success)
            {
                var level = heading.Groups[1].Value.Length;
                html.Append("<h").Append(level).Append('>').Append(Inline(heading.Groups[2].Value)).Append("</h").Append(level).Append('>');
                index++;
                continue;
            }

            if (Quote.IsMatch(line))
            {
                html.Append("<blockquote>");
                while (index < lines.Length && Quote.IsMatch(lines[index]))
                {
                    html.Append("<p>").Append(Inline(Quote.Match(lines[index]).Groups[1].Value)).Append("</p>");
                    index++;
                }

                html.Append("</blockquote>");
                continue;
            }

            if (Todo.IsMatch(line))
            {
                html.Append("<ul data-type=\"taskList\">");
                while (index < lines.Length && Todo.IsMatch(lines[index]))
                {
                    var todo = Todo.Match(lines[index]);
                    var done = todo.Groups[1].Value is "x" or "X";
                    html.Append("<li data-type=\"taskItem\" data-checked=\"").Append(done ? "true" : "false").Append("\"><label><input type=\"checkbox\"");
                    if (done) html.Append(" checked");
                    html.Append(" disabled></label><div><p>").Append(Inline(todo.Groups[2].Value)).Append("</p></div></li>");
                    index++;
                }

                html.Append("</ul>");
                continue;
            }

            if (Bullet.IsMatch(line))
            {
                html.Append("<ul>");
                while (index < lines.Length && Bullet.IsMatch(lines[index]) && !Todo.IsMatch(lines[index]))
                {
                    html.Append("<li><p>").Append(Inline(Bullet.Match(lines[index]).Groups[1].Value)).Append("</p></li>");
                    index++;
                }

                html.Append("</ul>");
                continue;
            }

            if (Ordered.IsMatch(line))
            {
                html.Append("<ol>");
                while (index < lines.Length && Ordered.IsMatch(lines[index]))
                {
                    html.Append("<li><p>").Append(Inline(Ordered.Match(lines[index]).Groups[1].Value)).Append("</p></li>");
                    index++;
                }

                html.Append("</ol>");
                continue;
            }

            var paragraph = new StringBuilder(line.Trim());
            index++;
            while (index < lines.Length && !string.IsNullOrWhiteSpace(lines[index]) && !StartsBlock(lines[index]))
            {
                paragraph.Append(' ').Append(lines[index].Trim());
                index++;
            }

            html.Append("<p>").Append(Inline(paragraph.ToString())).Append("</p>");
        }

        return html.Length == 0 ? "<p></p>" : html.ToString();
    }

    public static string ToMarkdown(string title, string? html)
    {
        var body = HtmlToMarkdown(html);
        var heading = string.IsNullOrWhiteSpace(title) ? "Untitled" : title.Trim();
        if (body.StartsWith("# ", StringComparison.Ordinal))
        {
            return body.TrimEnd() + "\n";
        }

        return "# " + heading + "\n\n" + body.TrimEnd() + "\n";
    }

    public static string SafeFileName(string title, Guid id)
    {
        var clean = string.Join(" ", (title ?? "").Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).Trim();
        if (string.IsNullOrWhiteSpace(clean))
        {
            clean = "Untitled";
        }

        if (clean.Length > 80)
        {
            clean = clean[..80].Trim();
        }

        return clean + " " + id.ToString("N")[..8] + ".md";
    }

    private static string HtmlToMarkdown(string? html)
    {
        var source = WikiAnchor.Replace(html ?? "", match => "[[" + WebUtility.HtmlDecode(Tags.Replace(match.Groups[1].Value, "")).Trim() + "]]");
        source = source.Replace("\r\n", "\n");
        var text = new StringBuilder();
        var index = 0;
        while (index < source.Length)
        {
            if (source[index] != '<')
            {
                var next = source.IndexOf('<', index);
                var chunk = next < 0 ? source[index..] : source[index..next];
                text.Append(WebUtility.HtmlDecode(chunk));
                index = next < 0 ? source.Length : next;
                continue;
            }

            var close = source.IndexOf('>', index);
            if (close < 0)
            {
                text.Append(WebUtility.HtmlDecode(source[index..]));
                break;
            }

            var raw = source[index..(close + 1)];
            var tag = TagName(raw);
            var closing = raw.StartsWith("</", StringComparison.Ordinal);
            if (tag is "h1" or "h2" or "h3")
            {
                if (!closing)
                {
                    var level = tag[1] - '0';
                    var inner = Inner(source, close + 1, tag, out var after);
                    text.Append('\n').Append('#', level).Append(' ').Append(InlineMarkdown(inner)).Append("\n\n");
                    index = after;
                    continue;
                }
            }
            else if (tag is "p" or "div" && !raw.Contains("data-type=\"database\"", StringComparison.OrdinalIgnoreCase) && !raw.Contains("data-type='database'", StringComparison.OrdinalIgnoreCase))
            {
                if (!closing)
                {
                    var inner = Inner(source, close + 1, tag, out var after);
                    var line = InlineMarkdown(inner).Trim();
                    if (line.Length > 0)
                    {
                        text.Append(line).Append("\n\n");
                    }

                    index = after;
                    continue;
                }
            }
            else if (tag is "blockquote" && !closing)
            {
                var inner = Inner(source, close + 1, tag, out var after);
                foreach (var line in HtmlToMarkdown(inner).Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    text.Append("> ").Append(line).Append('\n');
                }

                text.Append('\n');
                index = after;
                continue;
            }
            else if (tag is "pre" && !closing)
            {
                var inner = Inner(source, close + 1, tag, out var after);
                text.Append("```\n").Append(WebUtility.HtmlDecode(Tags.Replace(inner, "")).TrimEnd()).Append("\n```\n\n");
                index = after;
                continue;
            }
            else if (tag is "ul" or "ol")
            {
                if (!closing)
                {
                    var inner = Inner(source, close + 1, tag, out var after);
                    text.Append(ListMarkdown(inner, tag == "ol", raw.Contains("taskList", StringComparison.OrdinalIgnoreCase)));
                    index = after;
                    continue;
                }
            }
            else if (tag is "hr")
            {
                text.Append("---\n\n");
            }
            else if (tag is "br")
            {
                text.Append('\n');
            }
            else if ((tag is "div") && (raw.Contains("data-database-id", StringComparison.OrdinalIgnoreCase)))
            {
                var id = Attr(raw, "data-database-id");
                text.Append("![[database:").Append(id).Append("]]\n\n");
                if (!raw.EndsWith("/>", StringComparison.Ordinal))
                {
                    Inner(source, close + 1, tag, out var after);
                    index = after;
                    continue;
                }
            }

            index = close + 1;
        }

        var markdown = SafeRegex.Replace(text.ToString(), @"\n{3,}", "\n\n").Trim();
        return markdown.Length == 0 ? "" : markdown + "\n";
    }

    private static string ListMarkdown(string inner, bool ordered, bool todo)
    {
        var items = SafeRegex.Create(@"<li\b([^>]*)>(.*?)</li>", RegexOptions.IgnoreCase | RegexOptions.Singleline).Matches(inner);
        var text = new StringBuilder();
        var n = 1;
        foreach (Match item in items)
        {
            var body = InlineMarkdown(item.Groups[2].Value).Trim();
            if (todo || item.Groups[1].Value.Contains("taskItem", StringComparison.OrdinalIgnoreCase))
            {
                var done = item.Groups[1].Value.Contains("data-checked=\"true\"", StringComparison.OrdinalIgnoreCase)
                    || item.Groups[1].Value.Contains("checked", StringComparison.OrdinalIgnoreCase);
                text.Append("- [").Append(done ? 'x' : ' ').Append("] ").Append(body).Append('\n');
            }
            else if (ordered)
            {
                text.Append(n++).Append(". ").Append(body).Append('\n');
            }
            else
            {
                text.Append("- ").Append(body).Append('\n');
            }
        }

        return text.Append('\n').ToString();
    }

    private static string InlineMarkdown(string html)
    {
        var text = WikiAnchor.Replace(html, match => "[[" + WebUtility.HtmlDecode(Tags.Replace(match.Groups[1].Value, "")).Trim() + "]]");
        text = SafeRegex.Replace(text, @"<strong\b[^>]*>(.*?)</strong>", "**$1**", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        text = SafeRegex.Replace(text, @"<b\b[^>]*>(.*?)</b>", "**$1**", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        text = SafeRegex.Replace(text, @"<em\b[^>]*>(.*?)</em>", "*$1*", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        text = SafeRegex.Replace(text, @"<i\b[^>]*>(.*?)</i>", "*$1*", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        text = SafeRegex.Replace(text, @"<code\b[^>]*>(.*?)</code>", "`$1`", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        text = SafeRegex.Replace(text, @"<a\b[^>]*href\s*=\s*[""'](https://[^""']+)[""'][^>]*>(.*?)</a>", "[$2]($1)", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        text = Tags.Replace(text, "");
        return WebUtility.HtmlDecode(text).Replace('\n', ' ').Trim();
    }

    private static string Inner(string html, int start, string tag, out int after)
    {
        var open = "<" + tag;
        var close = "</" + tag;
        var depth = 1;
        var index = start;
        while (index < html.Length)
        {
            var nextOpen = html.IndexOf(open, index, StringComparison.OrdinalIgnoreCase);
            var nextClose = html.IndexOf(close, index, StringComparison.OrdinalIgnoreCase);
            if (nextClose < 0)
            {
                after = html.Length;
                return html[start..];
            }

            if (nextOpen >= 0 && nextOpen < nextClose && (nextOpen + open.Length >= html.Length || !char.IsLetterOrDigit(html[nextOpen + open.Length])))
            {
                depth++;
                index = nextOpen + open.Length;
                continue;
            }

            depth--;
            if (depth == 0)
            {
                after = html.IndexOf('>', nextClose);
                after = after < 0 ? html.Length : after + 1;
                return html[start..nextClose];
            }

            index = nextClose + close.Length;
        }

        after = html.Length;
        return html[start..];
    }

    private static string TagName(string raw)
    {
        var value = raw.Trim('<', '>', '/');
        var space = value.IndexOfAny([' ', '/', '\n', '\t']);
        return (space < 0 ? value : value[..space]).ToLowerInvariant();
    }

    private static string Attr(string raw, string name)
    {
        var match = SafeRegex.Create(name + @"\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase).Match(raw);
        return match.Success ? match.Groups[1].Value : "";
    }

    private static bool StartsBlock(string line) =>
        Heading.IsMatch(line.Trim()) || Todo.IsMatch(line) || Bullet.IsMatch(line) || Ordered.IsMatch(line) || Quote.IsMatch(line) || Fence.IsMatch(line) || Rule.IsMatch(line);

    private static string Inline(string text)
    {
        var encoded = WebUtility.HtmlEncode(text);
        encoded = Code.Replace(encoded, "<code>$1</code>");
        encoded = Wiki.Replace(encoded, match => $"[[{match.Groups[1].Value}]]");
        encoded = Link.Replace(encoded, match =>
        {
            var href = WebUtility.HtmlEncode(match.Groups[2].Value);
            return $"<a href=\"{href}\" target=\"_blank\" rel=\"noopener noreferrer\">{match.Groups[1].Value}</a>";
        });
        encoded = Bold.Replace(encoded, match => $"<strong>{(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value)}</strong>");
        encoded = Italic.Replace(encoded, match => $"<em>{(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value)}</em>");
        return encoded;
    }

    private static string Plain(string text) =>
        SafeRegex.Replace(text, @"[*_`]+", "").Trim();

    private static string TrimTitle(string title)
    {
        var clean = string.IsNullOrWhiteSpace(title) ? "Markdown" : title.Trim();
        return clean.Length <= 200 ? clean : clean[..200];
    }
}
