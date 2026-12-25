using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;

namespace NoteValut.Infrastructure.Services;

public sealed class LinkPreviewService(IHttpClientFactory http) : ILinkPreviewService
{
    private static readonly Regex TitleTag = new("<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex Meta = new("<meta\\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex Attr = new("([\\w:-]+)\\s*=\\s*([\"'])(.*?)\\2", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public async Task<LinkPreviewDto> ReadAsync(string url, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ValidationException("Enter an https link.");
        }

        await EnsurePublicAsync(uri, ct);
        var client = http.CreateClient("LinkPreview");
        using var response = await FollowAsync(client, uri, ct);
        var final = response.RequestMessage?.RequestUri ?? uri;
        await EnsurePublicAsync(final, ct);
        if (!response.IsSuccessStatusCode)
        {
            return new LinkPreviewDto(final.ToString(), final.Host, null);
        }

        var media = response.Content.Headers.ContentType?.MediaType ?? "";
        if (!media.Contains("html", StringComparison.OrdinalIgnoreCase) && media.Length > 0)
        {
            return new LinkPreviewDto(final.ToString(), final.Host, null);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);
        var buffer = new char[180_000];
        var read = await reader.ReadAsync(buffer, ct);
        var html = new string(buffer, 0, read);
        var title = FirstMeta(html, "og:title") ?? TitleTag.Match(html).Groups[1].Value;
        var description = FirstMeta(html, "og:description") ?? FirstMeta(html, "description");
        title = Clean(WebUtility.HtmlDecode(title));
        description = Clean(WebUtility.HtmlDecode(description ?? ""));
        if (string.IsNullOrWhiteSpace(title))
        {
            title = final.Host;
        }

        return new LinkPreviewDto(final.ToString(), title, string.IsNullOrWhiteSpace(description) ? null : description);
    }

    private static async Task<HttpResponseMessage> FollowAsync(HttpClient client, Uri uri, CancellationToken ct)
    {
        var current = uri;
        for (var hop = 0; hop < 4; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
            {
                var next = location.IsAbsoluteUri ? location : new Uri(current, location);
                response.Dispose();
                if (next.Scheme != Uri.UriSchemeHttps)
                {
                    throw new ValidationException("Enter an https link.");
                }

                await EnsurePublicAsync(next, ct);
                current = next;
                continue;
            }

            return response;
        }

        throw new ValidationException("That link could not be opened.");
    }

    private static async Task EnsurePublicAsync(Uri uri, CancellationToken ct)
    {
        if (uri.IsLoopback || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            throw new ValidationException("That link cannot be opened.");
        }

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(uri.DnsSafeHost, ct);
        }
        catch (SocketException)
        {
            throw new ValidationException("That link could not be opened.");
        }

        if (addresses.Length == 0 || addresses.Any(IsPrivate))
        {
            throw new ValidationException("That link cannot be opened.");
        }
    }

    private static bool IsPrivate(IPAddress address)
    {
        if (IPAddress.IsLoopback(address) || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6UniqueLocal)
        {
            return true;
        }

        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        var bytes = address.GetAddressBytes();
        return bytes[0] == 10
            || bytes[0] == 127
            || (bytes[0] == 169 && bytes[1] == 254)
            || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
            || (bytes[0] == 192 && bytes[1] == 168)
            || bytes[0] == 0;
    }

    private static string? FirstMeta(string html, string key)
    {
        foreach (Match tag in Meta.Matches(html))
        {
            string? property = null;
            string? name = null;
            string? content = null;
            foreach (Match attr in Attr.Matches(tag.Value))
            {
                var attrName = attr.Groups[1].Value;
                var value = attr.Groups[3].Value;
                if (attrName.Equals("property", StringComparison.OrdinalIgnoreCase)) property = value;
                if (attrName.Equals("name", StringComparison.OrdinalIgnoreCase)) name = value;
                if (attrName.Equals("content", StringComparison.OrdinalIgnoreCase)) content = value;
            }

            if (content is not null && (string.Equals(property, key, StringComparison.OrdinalIgnoreCase) || string.Equals(name, key, StringComparison.OrdinalIgnoreCase)))
            {
                return content;
            }
        }

        return null;
    }

    private static string Clean(string value)
    {
        var text = Regex.Replace(value ?? "", "\\s+", " ").Trim();
        return text.Length <= 240 ? text : text[..240];
    }
}
