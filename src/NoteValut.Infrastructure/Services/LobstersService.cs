using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;

namespace NoteValut.Infrastructure.Services;

public sealed class LobstersService(IHttpClientFactory http, IMemoryCache cache) : ILobstersService
{
    private static readonly HashSet<string> Feeds = new(StringComparer.OrdinalIgnoreCase)
    {
        "hottest", "newest"
    };

    private static readonly HashSet<string> Tags = new(StringComparer.OrdinalIgnoreCase)
    {
        "programming", "security", "rust", "go", "python", "javascript", "linux", "databases"
    };

    public async Task<PagedResult<LobstersStoryDto>> ListAsync(LobstersQuery query, CancellationToken ct = default)
    {
        var feed = Feeds.Contains(query.Feed) ? query.Feed.Trim().ToLowerInvariant() : "hottest";
        var tag = Tags.Contains(query.Tag ?? "") ? query.Tag!.Trim().ToLowerInvariant() : null;
        var search = FeedLink.Clip(query.Search, 80);
        var pageSize = Math.Clamp(query.PageSize <= 0 ? 8 : query.PageSize, 1, 20);

        var stories = string.IsNullOrWhiteSpace(search)
            ? await LoadFeedAsync(feed, tag, query.Refresh, ct)
            : await SearchAsync(search, feed, tag, query.Refresh, ct);

        var total = stories.Count;
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        var page = Math.Clamp(query.Page <= 0 ? 1 : query.Page, 1, totalPages);
        var items = stories
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select((story, index) => Copy(story, (page - 1) * pageSize + index + 1))
            .ToList();

        return new PagedResult<LobstersStoryDto>
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = total
        };
    }

    private async Task<IReadOnlyList<LobstersStoryDto>> SearchAsync(string search, string feed, string? tag, bool refresh, CancellationToken ct)
    {
        IReadOnlyList<LobstersStoryDto> pool;
        if (tag is not null)
        {
            pool = await LoadFeedAsync(feed, tag, refresh, ct);
        }
        else
        {
            var hottest = await LoadFeedAsync("hottest", null, refresh, ct);
            var newest = await LoadFeedAsync("newest", null, refresh, ct);
            pool = hottest
                .Concat(newest)
                .GroupBy(story => story.Id, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();
        }

        var needle = search.ToLowerInvariant();
        return pool.Where(story => Matches(story, needle)).ToList();
    }

    private static bool Matches(LobstersStoryDto story, string needle) =>
        story.Title.Contains(needle, StringComparison.OrdinalIgnoreCase)
        || (story.Host?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false)
        || (story.By?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false)
        || story.Tags.Any(tag => tag.Contains(needle, StringComparison.OrdinalIgnoreCase));

    private async Task<IReadOnlyList<LobstersStoryDto>> LoadFeedAsync(string feed, string? tag, bool refresh, CancellationToken ct)
    {
        var key = $"lobsters:{feed}:{tag ?? "-"}";
        if (!refresh && cache.TryGetValue(key, out IReadOnlyList<LobstersStoryDto>? cached) && cached is not null)
        {
            return cached;
        }

        var path = tag is null ? $"{feed}.json" : $"t/{Uri.EscapeDataString(tag)}.json";

        var client = http.CreateClient("Lobsters");
        try
        {
            var payload = await client.GetFromJsonAsync<LobstersItem[]>(path, ct) ?? [];
            var stories = payload
                .Select((item, index) => Map(item, index + 1))
                .Where(story => story is not null)
                .Cast<LobstersStoryDto>()
                .ToList();
            cache.Set(key, stories, TimeSpan.FromMinutes(2));
            return stories;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or NotSupportedException)
        {
            throw new InvalidOperationException("Lobsters could not be loaded.", ex);
        }
    }

    private static LobstersStoryDto? Map(LobstersItem item, int rank)
    {
        if (string.IsNullOrWhiteSpace(item.ShortId) || string.IsNullOrWhiteSpace(item.Title))
        {
            return null;
        }

        var discussion = string.IsNullOrWhiteSpace(item.CommentsUrl)
            ? $"https://lobste.rs/s/{item.ShortId}"
            : item.CommentsUrl;
        var (href, host) = FeedLink.Resolve(item.Url, discussion);
        var posted = DateTimeOffset.TryParse(item.CreatedAt, out var parsed) ? parsed : DateTimeOffset.UtcNow;
        var tags = (item.Tags ?? [])
            .Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Select(tag => tag.Trim())
            .Take(4)
            .ToList();

        return new LobstersStoryDto
        {
            Id = item.ShortId,
            Rank = rank,
            Title = item.Title.Trim(),
            Href = href,
            DiscussionHref = discussion,
            Host = host,
            By = string.IsNullOrWhiteSpace(item.SubmitterUser) ? null : item.SubmitterUser,
            Score = item.Score,
            Comments = item.CommentCount,
            PostedAt = posted,
            Tags = tags
        };
    }

    private static LobstersStoryDto Copy(LobstersStoryDto story, int rank) => new()
    {
        Id = story.Id,
        Rank = rank,
        Title = story.Title,
        Href = story.Href,
        DiscussionHref = story.DiscussionHref,
        Host = story.Host,
        By = story.By,
        Score = story.Score,
        Comments = story.Comments,
        PostedAt = story.PostedAt,
        Tags = story.Tags
    };

    private sealed class LobstersItem
    {
        [JsonPropertyName("short_id")]
        public string? ShortId { get; set; }
        [JsonPropertyName("created_at")]
        public string? CreatedAt { get; set; }
        public string? Title { get; set; }
        public string? Url { get; set; }
        public int Score { get; set; }
        [JsonPropertyName("comment_count")]
        public int CommentCount { get; set; }
        [JsonPropertyName("submitter_user")]
        public string? SubmitterUser { get; set; }
        public List<string>? Tags { get; set; }
        [JsonPropertyName("comments_url")]
        public string? CommentsUrl { get; set; }
    }
}
