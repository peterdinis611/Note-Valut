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
}
