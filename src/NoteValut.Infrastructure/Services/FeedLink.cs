namespace NoteValut.Infrastructure.Services;

internal static class FeedLink
{
    public static (string Href, string? Host) Resolve(string? url, string fallback)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            var host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
            return (uri.ToString(), host);
        }

        return (fallback, null);
    }

    public static string Clip(string? value, int max)
    {
        var text = value?.Trim() ?? "";
        return text.Length <= max ? text : text[..max];
    }
}
