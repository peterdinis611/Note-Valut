namespace NoteValut.Application.Common;

public static class SearchIndex
{
    public static string ForNote(string? title, string? html) =>
        Build(title, NoteHtml.PlainText(html));

    public static string ForTemplate(string? title, string? summary, string? html) =>
        Build(title, summary, NoteHtml.PlainText(html));

    public static string Build(params string?[] parts)
    {
        var text = string.Join('\n', parts.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part!.Trim()));
        return text.ToLowerInvariant();
    }

    public static string LikePattern(string term)
    {
        var escaped = term.Trim().ToLowerInvariant()
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
        return $"%{escaped}%";
    }

    public static string Clip(string? text, int max = 240)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "";
        }

        var value = text.Trim();
        return value.Length <= max ? value : value[..max].TrimEnd() + "…";
    }
}
