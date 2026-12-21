using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NoteValut.Infrastructure.Services;

internal static class PlainText
{
    public static string FromHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var text = Regex.Replace(html, @"<(br|BR)\s*/?>", "\n");
        text = Regex.Replace(text, @"</(p|div|h[1-6]|li|tr)>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<[^>]+>", " ");
        text = WebUtility.HtmlDecode(text);
        text = Regex.Replace(text, @"[ \t]+", " ");
        text = Regex.Replace(text, @"\n{3,}", "\n\n");
        return text.Trim();
    }

    public static string FromAdf(JsonElement node)
    {
        var builder = new StringBuilder();
        Walk(node, builder);
        return Regex.Replace(builder.ToString(), @"\n{3,}", "\n\n").Trim();
    }

    public static string Clip(string value, int max) =>
        value.Length <= max ? value : value[..max];

    private static void Walk(JsonElement node, StringBuilder builder)
    {
        if (node.ValueKind == JsonValueKind.String)
        {
            builder.Append(node.GetString());
            return;
        }

        if (node.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (node.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
        {
            builder.Append(text.GetString());
        }

        if (node.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in content.EnumerateArray())
            {
                Walk(child, builder);
            }
        }

        var type = node.TryGetProperty("type", out var kind) ? kind.GetString() : null;
        if (type is "paragraph" or "heading" or "blockquote" or "listItem" or "hardBreak")
        {
            builder.Append('\n');
        }
    }
}
