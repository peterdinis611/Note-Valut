using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace NoteValut.Application.Common;

public sealed class TemplateStencilBlock
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Kind { get; set; } = "text";
    public string Text { get; set; } = "";
    public string Body { get; set; } = "";
    public string Tone { get; set; } = "note";
    public bool Open { get; set; } = true;
    public List<string> Items { get; set; } = [];
    public List<bool> Done { get; set; } = [];
    public List<List<string>> Rows { get; set; } = [];
}

public static class TemplateStencil
{
    public static readonly string[] Kinds =
    [
        "h1", "h2", "h3", "text", "bullet", "ordered", "todo", "quote", "callout", "toggle", "divider", "code", "table"
    ];

    public static readonly string[] Tones = ["note", "warn", "ok"];

    private static readonly Regex Tag = SafeRegex.Create(
        @"</?([a-zA-Z0-9]+)([^>]*)>",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static List<TemplateStencilBlock> Parse(string? html)
    {
        var source = string.IsNullOrWhiteSpace(html) ? "<p></p>" : html.Trim();
        var blocks = new List<TemplateStencilBlock>();
        var index = 0;
        while (index < source.Length)
        {
            SkipSpace(source, ref index);
            if (index >= source.Length)
            {
                break;
            }

            if (source[index] != '<')
            {
                var next = source.IndexOf('<', index);
                var text = Plain(next < 0 ? source[index..] : source[index..next]);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    blocks.Add(TextBlock("text", text));
                }

                index = next < 0 ? source.Length : next;
                continue;
            }

            if (!TryReadTag(source, index, out var tag, out var closing, out var selfClosing, out var attrs, out var afterOpen))
            {
                break;
            }

            if (closing)
            {
                index = afterOpen;
                continue;
            }

            if (tag is "br")
            {
                index = afterOpen;
                continue;
            }

            if (tag is "hr" || selfClosing)
            {
                if (tag is "hr")
                {
                    blocks.Add(new TemplateStencilBlock { Kind = "divider" });
                }

                index = afterOpen;
                continue;
            }

            var innerEnd = FindClose(source, afterOpen, tag);
            var inner = innerEnd >= afterOpen ? source[afterOpen..innerEnd] : source[afterOpen..];
            index = innerEnd >= 0 ? SkipClose(source, innerEnd, tag) : source.Length;
            blocks.AddRange(FromElement(tag, attrs, inner));
        }

        if (blocks.Count == 0)
        {
            blocks.Add(TextBlock("text", ""));
        }

        return blocks;
    }

    public static string Serialize(IEnumerable<TemplateStencilBlock> blocks)
    {
        var html = new StringBuilder();
        foreach (var block in blocks)
        {
            html.Append(SerializeBlock(block));
        }

        return html.Length == 0 ? "<p></p>" : html.ToString();
    }

    public static TemplateStencilBlock Create(string kind)
    {
        kind = Kinds.Contains(kind) ? kind : "text";
        return kind switch
        {
            "bullet" or "ordered" => new TemplateStencilBlock { Kind = kind, Items = [""] },
            "todo" => new TemplateStencilBlock { Kind = kind, Items = [""], Done = [false] },
            "table" => new TemplateStencilBlock
            {
                Kind = kind,
                Rows = [["", ""], ["", ""]]
            },
            "divider" => new TemplateStencilBlock { Kind = kind },
            "callout" => new TemplateStencilBlock { Kind = kind, Tone = "note" },
            "toggle" => new TemplateStencilBlock { Kind = kind, Open = true },
            _ => new TemplateStencilBlock { Kind = kind }
        };
    }

    public static TemplateStencilBlock Clone(TemplateStencilBlock block) => new()
    {
        Kind = block.Kind,
        Text = block.Text,
        Body = block.Body,
        Tone = NormalizeTone(block.Tone),
        Open = block.Open,
        Items = [.. block.Items],
        Done = [.. block.Done],
        Rows = block.Rows.Select(row => row.ToList()).ToList()
    };

    public static void Convert(TemplateStencilBlock block, string kind)
    {
        kind = Kinds.Contains(kind) ? kind : block.Kind;
        if (kind == block.Kind)
        {
            return;
        }

        var text = block.Text;
        if (string.IsNullOrWhiteSpace(text) && block.Items.Count > 0)
        {
            text = string.Join(" ", block.Items.Where(item => !string.IsNullOrWhiteSpace(item)));
        }

        if (string.IsNullOrWhiteSpace(text) && block.Rows.Count > 0)
        {
            text = string.Join(" ", block.Rows.SelectMany(row => row).Where(cell => !string.IsNullOrWhiteSpace(cell)));
        }

        var body = string.IsNullOrWhiteSpace(block.Body) ? text : block.Body;
        var items = block.Items.Count > 0 ? block.Items.ToList() : [text];
        var done = block.Done.Count == items.Count ? block.Done.ToList() : items.Select(_ => false).ToList();
        var rows = block.Rows.Count > 0
            ? block.Rows.Select(row => row.ToList()).ToList()
            : new List<List<string>> { new() { text, "" }, new() { "", "" } };

        block.Kind = kind;
        block.Text = kind is "bullet" or "ordered" or "todo" or "table" or "divider" ? "" : text;
        block.Body = kind == "toggle" ? body : "";
        block.Tone = NormalizeTone(block.Tone);
        block.Open = kind != "toggle" || block.Open;
        block.Items = kind is "bullet" or "ordered" or "todo" ? items : [];
        block.Done = kind == "todo" ? done : [];
        block.Rows = kind == "table" ? rows : [];
    }

    public static string NormalizeTone(string? tone) =>
        Tones.Contains(tone) ? tone! : "note";

    private static IEnumerable<TemplateStencilBlock> FromElement(string tag, string attrs, string inner)
    {
        switch (tag)
        {
            case "h1":
            case "h2":
            case "h3":
                yield return TextBlock(tag, Plain(inner));
                yield break;
            case "p":
                yield return TextBlock("text", Plain(inner));
                yield break;
            case "blockquote":
                yield return TextBlock("quote", Plain(inner));
                yield break;
            case "aside" when attrs.Contains("callout", StringComparison.OrdinalIgnoreCase):
                yield return new TemplateStencilBlock
                {
                    Kind = "callout",
                    Text = Plain(inner),
                    Tone = NormalizeTone(Attr(attrs, "data-tone"))
                };
                yield break;
            case "pre":
                yield return TextBlock("code", Plain(inner));
                yield break;
            case "hr":
                yield return new TemplateStencilBlock { Kind = "divider" };
                yield break;
            case "ul" when attrs.Contains("taskList", StringComparison.OrdinalIgnoreCase) || inner.Contains("taskItem", StringComparison.OrdinalIgnoreCase):
                yield return ListBlock("todo", inner, tasks: true);
                yield break;
            case "ul":
                yield return ListBlock("bullet", inner, tasks: false);
                yield break;
            case "ol":
                yield return ListBlock("ordered", inner, tasks: false);
                yield break;
            case "table":
                yield return TableBlock(inner);
                yield break;
            case "div" when attrs.Contains("toggle", StringComparison.OrdinalIgnoreCase):
                yield return ToggleBlock(attrs, inner);
                yield break;
            case "div":
            case "section":
            case "article":
                foreach (var child in Parse(inner))
                {
                    yield return child;
                }

                yield break;
            default:
                var text = Plain(inner);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    yield return TextBlock("text", text);
                }

                yield break;
        }
    }

    private static TemplateStencilBlock ListBlock(string kind, string inner, bool tasks)
    {
        var items = new List<string>();
        var done = new List<bool>();
        var index = 0;
        while (index < inner.Length)
        {
            var start = inner.IndexOf("<li", index, StringComparison.OrdinalIgnoreCase);
            if (start < 0)
            {
                break;
            }

            if (!TryReadTag(inner, start, out _, out _, out _, out var attrs, out var afterOpen))
            {
                break;
            }

            var end = FindClose(inner, afterOpen, "li");
            var body = end >= afterOpen ? inner[afterOpen..end] : inner[afterOpen..];
            items.Add(Plain(body));
            done.Add(attrs.Contains("data-checked=\"true\"", StringComparison.OrdinalIgnoreCase) ||
                     attrs.Contains("data-checked='true'", StringComparison.OrdinalIgnoreCase) ||
                     body.Contains("checked", StringComparison.OrdinalIgnoreCase));
            index = end >= 0 ? SkipClose(inner, end, "li") : inner.Length;
        }

        if (items.Count == 0)
        {
            items.Add("");
            done.Add(false);
        }

        return new TemplateStencilBlock
        {
            Kind = kind,
            Items = items,
            Done = tasks ? done : []
        };
    }

    private static TemplateStencilBlock TableBlock(string inner)
    {
        var rows = new List<List<string>>();
        var index = 0;
        while (index < inner.Length)
        {
            var start = inner.IndexOf("<tr", index, StringComparison.OrdinalIgnoreCase);
            if (start < 0)
            {
                break;
            }

            if (!TryReadTag(inner, start, out _, out _, out _, out _, out var afterOpen))
            {
                break;
            }

            var end = FindClose(inner, afterOpen, "tr");
            var body = end >= afterOpen ? inner[afterOpen..end] : inner[afterOpen..];
            var cells = new List<string>();
            var cellAt = 0;
            while (cellAt < body.Length)
            {
                var cellStart = IndexOfCell(body, cellAt);
                if (cellStart < 0)
                {
                    break;
                }

                if (!TryReadTag(body, cellStart, out var cellTag, out _, out _, out _, out var cellOpen))
                {
                    break;
                }

                var cellEnd = FindClose(body, cellOpen, cellTag);
                cells.Add(Plain(cellEnd >= cellOpen ? body[cellOpen..cellEnd] : body[cellOpen..]));
                cellAt = cellEnd >= 0 ? SkipClose(body, cellEnd, cellTag) : body.Length;
            }

            if (cells.Count > 0)
            {
                rows.Add(cells);
            }

            index = end >= 0 ? SkipClose(inner, end, "tr") : inner.Length;
        }

        if (rows.Count == 0)
        {
            rows.Add(["", ""]);
            rows.Add(["", ""]);
        }

        return new TemplateStencilBlock { Kind = "table", Rows = rows };
    }

    private static string SerializeBlock(TemplateStencilBlock block) => block.Kind switch
    {
        "h1" => $"<h1>{Encode(block.Text)}</h1>",
        "h2" => $"<h2>{Encode(block.Text)}</h2>",
        "h3" => $"<h3>{Encode(block.Text)}</h3>",
        "quote" => $"<blockquote><p>{Encode(block.Text)}</p></blockquote>",
        "callout" => $"<aside data-type=\"callout\" data-tone=\"{NormalizeTone(block.Tone)}\"><p>{Encode(block.Text)}</p></aside>",
        "toggle" => ToggleHtml(block),
        "code" => $"<pre><code>{Encode(block.Text)}</code></pre>",
        "divider" => "<hr>",
        "bullet" => ListHtml("ul", block.Items, null),
        "ordered" => ListHtml("ol", block.Items, null),
        "todo" => ListHtml("ul", block.Items, block.Done),
        "table" => TableHtml(block.Rows),
        _ => $"<p>{Encode(block.Text)}</p>"
    };

    private static string ListHtml(string tag, List<string> items, List<bool>? done)
    {
        var html = new StringBuilder();
        html.Append(done is null ? $"<{tag}>" : "<ul data-type=\"taskList\">");
        var rows = items.Count == 0 ? [""] : items;
        for (var i = 0; i < rows.Count; i++)
        {
            if (done is null)
            {
                html.Append("<li><p>").Append(Encode(rows[i])).Append("</p></li>");
                continue;
            }

            var checkedAttr = i < done.Count && done[i] ? "true" : "false";
            var input = checkedAttr == "true" ? "<input type=\"checkbox\" checked>" : "<input type=\"checkbox\">";
            html.Append("<li data-checked=\"").Append(checkedAttr).Append("\" data-type=\"taskItem\"><label>")
                .Append(input).Append("<span></span></label><div><p>")
                .Append(Encode(rows[i])).Append("</p></div></li>");
        }

        html.Append(done is null ? $"</{tag}>" : "</ul>");
        return html.ToString();
    }

    private static string TableHtml(List<List<string>> rows)
    {
        var html = new StringBuilder("<table><tbody>");
        var source = rows.Count == 0 ? new List<List<string>> { new() { "", "" }, new() { "", "" } } : rows;
        for (var r = 0; r < source.Count; r++)
        {
            html.Append("<tr>");
            var cells = source[r].Count == 0 ? ["", ""] : source[r];
            foreach (var cell in cells)
            {
                html.Append(r == 0 ? "<th><p>" : "<td><p>")
                    .Append(Encode(cell))
                    .Append(r == 0 ? "</p></th>" : "</p></td>");
            }

            html.Append("</tr>");
        }

        html.Append("</tbody></table>");
        return html.ToString();
    }

    private static TemplateStencilBlock ToggleBlock(string attrs, string inner)
    {
        var title = InnerOf(inner, "toggle-title");
        var body = InnerOf(inner, "toggle-body");
        var open = !attrs.Contains("data-open=\"false\"", StringComparison.OrdinalIgnoreCase)
                   && !attrs.Contains("data-open='false'", StringComparison.OrdinalIgnoreCase);
        return new TemplateStencilBlock
        {
            Kind = "toggle",
            Text = string.IsNullOrWhiteSpace(title) ? Plain(inner) : Plain(title),
            Body = Plain(body),
            Open = open
        };
    }

    private static string ToggleHtml(TemplateStencilBlock block)
    {
        var open = block.Open ? "true" : "false";
        return $"<div data-type=\"toggle\" data-open=\"{open}\"><p data-type=\"toggle-title\">{Encode(block.Text)}</p><div data-type=\"toggle-body\"><p>{Encode(block.Body)}</p></div></div>";
    }

    private static string InnerOf(string html, string marker)
    {
        var at = html.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (at < 0)
        {
            return "";
        }

        var open = html.LastIndexOf('<', at);
        if (open < 0 || !TryReadTag(html, open, out var tag, out _, out _, out _, out var after))
        {
            return "";
        }

        var end = FindClose(html, after, tag);
        return end >= after ? html[after..end] : html[after..];
    }

    private static string Attr(string attrs, string name)
    {
        var match = SafeRegex.Create(name + "\\s*=\\s*[\"']([^\"']*)[\"']", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Match(attrs);
        return match.Success ? match.Groups[1].Value : "";
    }

    private static TemplateStencilBlock TextBlock(string kind, string text) => new() { Kind = kind, Text = text };

    private static string Encode(string? value) => WebUtility.HtmlEncode(value ?? "");

    private static string Plain(string html)
    {
        var text = Tag.Replace(html, " ");
        text = WebUtility.HtmlDecode(text);
        return SafeRegex.Replace(text, @"\s+", " ").Trim();
    }

    private static void SkipSpace(string source, ref int index)
    {
        while (index < source.Length && char.IsWhiteSpace(source[index]))
        {
            index++;
        }
    }

    private static bool TryReadTag(string source, int index, out string tag, out bool closing, out bool selfClosing, out string attrs, out int after)
    {
        tag = "";
        closing = false;
        selfClosing = false;
        attrs = "";
        after = index;
        if (index >= source.Length || source[index] != '<')
        {
            return false;
        }

        var end = source.IndexOf('>', index + 1);
        if (end < 0)
        {
            return false;
        }

        var raw = source[(index + 1)..end].Trim();
        after = end + 1;
        if (raw.StartsWith('/'))
        {
            closing = true;
            raw = raw[1..].Trim();
        }

        if (raw.EndsWith('/'))
        {
            selfClosing = true;
            raw = raw[..^1].Trim();
        }

        var space = raw.IndexOfAny([' ', '\t', '\n', '\r']);
        tag = (space < 0 ? raw : raw[..space]).ToLowerInvariant();
        attrs = space < 0 ? "" : raw[space..];
        return tag.Length > 0;
    }

    private static int FindClose(string source, int from, string tag)
    {
        var depth = 1;
        var index = from;
        while (index < source.Length)
        {
            var next = source.IndexOf('<', index);
            if (next < 0)
            {
                return -1;
            }

            if (!TryReadTag(source, next, out var name, out var closing, out var selfClosing, out _, out var after))
            {
                return -1;
            }

            if (name == tag && !selfClosing)
            {
                depth += closing ? -1 : 1;
                if (depth == 0)
                {
                    return next;
                }
            }

            index = after;
        }

        return -1;
    }

    private static int SkipClose(string source, int closeAt, string tag)
    {
        return TryReadTag(source, closeAt, out var name, out var closing, out _, out _, out var after) && closing && name == tag
            ? after
            : closeAt;
    }

    private static int IndexOfCell(string body, int from)
    {
        var th = body.IndexOf("<th", from, StringComparison.OrdinalIgnoreCase);
        var td = body.IndexOf("<td", from, StringComparison.OrdinalIgnoreCase);
        if (th < 0) return td;
        if (td < 0) return th;
        return Math.Min(th, td);
    }
}
