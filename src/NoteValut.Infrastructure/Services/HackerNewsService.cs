using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Caching.Memory;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;

namespace NoteValut.Infrastructure.Services;

public sealed class HackerNewsService(IHttpClientFactory http, IMemoryCache cache) : IHackerNewsService
{
    private static readonly HashSet<string> Feeds = new(StringComparer.OrdinalIgnoreCase)
    {
        "top", "new", "best", "ask", "show"
    };

    public async Task<PagedResult<HackerNewsStoryDto>> ListAsync(HackerNewsQuery query, CancellationToken ct = default)
    {
        var search = query.Search?.Trim();
        if (!string.IsNullOrWhiteSpace(search))
        {
            return await SearchAsync(search, query, ct);
        }

        var feed = Feeds.Contains(query.Feed) ? query.Feed.Trim().ToLowerInvariant() : "top";
        var pageSize = Math.Clamp(query.PageSize <= 0 ? 20 : query.PageSize, 1, 40);
        var ids = await LoadIdsAsync(feed, query.Refresh, ct);
        var total = ids.Count;
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        var page = Math.Clamp(query.Page <= 0 ? 1 : query.Page, 1, totalPages);
        var offset = (page - 1) * pageSize;
        var slice = ids.Skip(offset).Take(pageSize).ToArray();

        var client = http.CreateClient("HackerNews");
        var loaded = await Task.WhenAll(slice.Select((id, index) => LoadStoryAsync(client, id, offset + index + 1, query.Refresh, ct)));
        var items = loaded.Where(story => story is not null).Cast<HackerNewsStoryDto>().ToList();

        return new PagedResult<HackerNewsStoryDto>
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = total
        };
    }

    private async Task<PagedResult<HackerNewsStoryDto>> SearchAsync(string search, HackerNewsQuery query, CancellationToken ct)
    {
        if (search.Length > 80)
        {
            search = search[..80];
        }

        var pageSize = Math.Clamp(query.PageSize <= 0 ? 8 : query.PageSize, 1, 20);
        var page = Math.Max(1, query.Page);
        var feed = Feeds.Contains(query.Feed) ? query.Feed.Trim().ToLowerInvariant() : "top";
        var tags = feed switch
        {
            "ask" => "ask_hn",
            "show" => "show_hn",
            _ => "story"
        };
        var key = $"hn:search:{tags}:{page}:{pageSize}:{search.ToLowerInvariant()}";
        if (!query.Refresh && cache.TryGetValue(key, out PagedResult<HackerNewsStoryDto>? cached) && cached is not null)
        {
            return cached;
        }

        var client = http.CreateClient("HackerNewsSearch");
        try
        {
            var url = $"search?query={Uri.EscapeDataString(search)}&tags={tags}&page={page - 1}&hitsPerPage={pageSize}";
            var payload = await client.GetFromJsonAsync<AlgoliaSearch>(url, ct) ?? new AlgoliaSearch();
            var items = payload.Hits
                .Select((hit, index) => MapHit(hit, (page - 1) * pageSize + index + 1))
                .Where(story => story is not null)
                .Cast<HackerNewsStoryDto>()
                .ToList();
            var result = new PagedResult<HackerNewsStoryDto>
            {
                Items = items,
                Page = Math.Clamp(page, 1, Math.Max(1, payload.NbPages)),
                PageSize = pageSize,
                TotalCount = Math.Min(payload.NbHits, Math.Max(payload.NbPages, 1) * pageSize)
            };
            cache.Set(key, result, TimeSpan.FromMinutes(1));
            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or NotSupportedException)
        {
            throw new InvalidOperationException("Hacker News could not be loaded.", ex);
        }
    }

    private static HackerNewsStoryDto? MapHit(AlgoliaHit hit, int rank)
    {
        if (!int.TryParse(hit.ObjectId, out var id) || string.IsNullOrWhiteSpace(hit.Title))
        {
            return null;
        }

        var discussion = $"https://news.ycombinator.com/item?id={id}";
        var href = discussion;
        string? host = null;
        if (Uri.TryCreate(hit.Url, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            href = uri.ToString();
            host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
        }

        return new HackerNewsStoryDto
        {
            Id = id,
            Rank = rank,
            Title = WebUtility.HtmlDecode(hit.Title).Trim(),
            Href = href,
            DiscussionHref = discussion,
            Host = host,
            By = string.IsNullOrWhiteSpace(hit.Author) ? null : hit.Author,
            Score = hit.Points ?? 0,
            Comments = hit.NumComments ?? 0,
            PostedAt = hit.CreatedAtI is > 0 ? DateTimeOffset.FromUnixTimeSeconds(hit.CreatedAtI.Value) : DateTimeOffset.UtcNow,
            Kind = "story"
        };
    }

    private async Task<IReadOnlyList<int>> LoadIdsAsync(string feed, bool refresh, CancellationToken ct)
    {
        var key = $"hn:feed:{feed}";
        if (!refresh && cache.TryGetValue(key, out IReadOnlyList<int>? cached) && cached is not null)
        {
            return cached;
        }

        var client = http.CreateClient("HackerNews");
        try
        {
            var ids = await client.GetFromJsonAsync<int[]>($"{feed}stories.json", ct) ?? [];
            cache.Set(key, ids, TimeSpan.FromMinutes(2));
            return ids;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or NotSupportedException)
        {
            throw new InvalidOperationException("Hacker News could not be loaded.", ex);
        }
    }

    private async Task<HackerNewsStoryDto?> LoadStoryAsync(HttpClient client, int id, int rank, bool refresh, CancellationToken ct)
    {
        var key = $"hn:item:{id}";
        HnItem? item = null;
        if (!refresh && cache.TryGetValue(key, out HnItem? cached))
        {
            item = cached;
        }
        else
        {
            try
            {
                item = await client.GetFromJsonAsync<HnItem>($"item/{id}.json", ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or NotSupportedException)
            {
                return null;
            }

            if (item is not null)
            {
                cache.Set(key, item, TimeSpan.FromMinutes(10));
            }
        }

        if (item is null || item.Deleted == true || item.Dead == true || string.IsNullOrWhiteSpace(item.Title))
        {
            return null;
        }

        var discussion = $"https://news.ycombinator.com/item?id={item.Id}";
        var href = discussion;
        string? host = null;
        if (Uri.TryCreate(item.Url, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            href = uri.ToString();
            host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
        }

        var posted = item.Time is > 0
            ? DateTimeOffset.FromUnixTimeSeconds(item.Time.Value)
            : DateTimeOffset.UtcNow;

        return new HackerNewsStoryDto
        {
            Id = item.Id,
            Rank = rank,
            Title = WebUtility.HtmlDecode(item.Title).Trim(),
            Href = href,
            DiscussionHref = discussion,
            Host = host,
            By = string.IsNullOrWhiteSpace(item.By) ? null : item.By,
            Score = item.Score ?? 0,
            Comments = item.Descendants ?? 0,
            PostedAt = posted,
            Kind = string.IsNullOrWhiteSpace(item.Type) ? "story" : item.Type
        };
    }

    private sealed class HnItem
    {
        public int Id { get; set; }
        public bool? Deleted { get; set; }
        public bool? Dead { get; set; }
        public string? Type { get; set; }
        public string? By { get; set; }
        public long? Time { get; set; }
        public string? Title { get; set; }
        public string? Url { get; set; }
        public int? Score { get; set; }
        public int? Descendants { get; set; }
    }

    private sealed class AlgoliaSearch
    {
        public List<AlgoliaHit> Hits { get; set; } = [];
        public int NbHits { get; set; }
        public int NbPages { get; set; }
    }

    private sealed class AlgoliaHit
    {
        [System.Text.Json.Serialization.JsonPropertyName("objectID")]
        public string? ObjectId { get; set; }
        public string? Title { get; set; }
        public string? Url { get; set; }
        public string? Author { get; set; }
        public int? Points { get; set; }
        [System.Text.Json.Serialization.JsonPropertyName("num_comments")]
        public int? NumComments { get; set; }
        [System.Text.Json.Serialization.JsonPropertyName("created_at_i")]
        public long? CreatedAtI { get; set; }
    }
}
