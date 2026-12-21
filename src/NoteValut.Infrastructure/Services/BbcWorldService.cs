using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Caching.Memory;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;

namespace NoteValut.Infrastructure.Services;

public sealed class BbcWorldService(IHttpClientFactory http, IMemoryCache cache) : IBbcWorldService
{
    private static readonly XNamespace Media = "http://search.yahoo.com/mrss/";
    private static readonly HashSet<string> StoryHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "bbc.co.uk", "www.bbc.co.uk", "bbc.com", "www.bbc.com"
    };
    private static readonly Regex Tags = new("<[^>]+>", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private const string CacheKey = "bbc:world";

    public async Task<PagedResult<BbcStoryDto>> ListAsync(BbcQuery query, CancellationToken ct = default)
    {
        var search = FeedLink.Clip(query.Search, 80);
        var pageSize = Math.Clamp(query.PageSize <= 0 ? 6 : query.PageSize, 1, 12);
        var stories = await LoadAsync(query.Refresh, ct);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var needle = search.ToLowerInvariant();
            stories = stories.Where(story => Matches(story, needle)).ToList();
        }

        var total = stories.Count;
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        var page = Math.Clamp(query.Page <= 0 ? 1 : query.Page, 1, totalPages);
        var items = stories
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select((story, index) => Copy(story, (page - 1) * pageSize + index + 1))
            .ToList();

        return new PagedResult<BbcStoryDto>
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = total
        };
    }

    private static bool Matches(BbcStoryDto story, string needle) =>
        story.Title.Contains(needle, StringComparison.OrdinalIgnoreCase)
        || (story.Summary?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false);

    private async Task<IReadOnlyList<BbcStoryDto>> LoadAsync(bool refresh, CancellationToken ct)
    {
        if (!refresh && cache.TryGetValue(CacheKey, out IReadOnlyList<BbcStoryDto>? cached) && cached is not null)
        {
            return cached;
        }

        var client = http.CreateClient("BbcWorld");
        try
        {
            using var response = await client.GetAsync("news/world/rss.xml", HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                Async = true
            });
            var document = await XDocument.LoadAsync(reader, LoadOptions.None, ct);
            var stories = document.Root?
                .Element("channel")?
                .Elements("item")
                .Select(Map)
                .Where(story => story is not null)
                .Cast<BbcStoryDto>()
                .GroupBy(story => story.Id, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .Take(40)
                .ToList() ?? [];
            cache.Set(CacheKey, stories, TimeSpan.FromMinutes(4));
            return stories;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or XmlException or InvalidOperationException)
        {
            throw new InvalidOperationException("BBC World could not be loaded.", ex);
        }
    }

    private static BbcStoryDto? Map(XElement item)
    {
        var title = Clean(item.Element("title")?.Value);
        var link = item.Element("link")?.Value?.Trim();
        if (string.IsNullOrWhiteSpace(title) || !TryStory(link, out var href))
        {
            return null;
        }

        var guid = Clean(item.Element("guid")?.Value);
        var id = string.IsNullOrWhiteSpace(guid) ? href : guid;
        var posted = DateTimeOffset.TryParse(item.Element("pubDate")?.Value, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var parsed)
            ? parsed
            : DateTimeOffset.UtcNow;
        var summary = Clean(item.Element("description")?.Value);
        if (summary.Length > 220)
        {
            summary = summary[..220].TrimEnd() + "…";
        }

        return new BbcStoryDto
        {
            Id = id,
            Title = title,
            Href = href,
            Summary = string.IsNullOrWhiteSpace(summary) ? null : summary,
            Image = ImageUrl(item),
            PostedAt = posted
        };
    }

    private static string? ImageUrl(XElement item)
    {
        var raw = item.Element(Media + "thumbnail")?.Attribute("url")?.Value
                  ?? item.Element(Media + "content")?.Attribute("url")?.Value;
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !uri.Host.Equals("ichef.bbci.co.uk", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return uri.ToString();
    }

    private static bool TryStory(string? link, out string href)
    {
        href = "";
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            || !StoryHosts.Contains(uri.Host))
        {
            return false;
        }

        href = uri.GetLeftPart(UriPartial.Path);
        return true;
    }

    private static string Clean(string? value)
    {
        var text = Tags.Replace(value ?? "", " ");
        return string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static BbcStoryDto Copy(BbcStoryDto story, int rank) => new()
    {
        Id = story.Id,
        Rank = rank,
        Title = story.Title,
        Href = story.Href,
        Summary = story.Summary,
        Image = story.Image,
        PostedAt = story.PostedAt
    };
}
