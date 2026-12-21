using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;

namespace NoteValut.Infrastructure.Services;

public sealed class DevService(IHttpClientFactory http, IMemoryCache cache) : IDevService
{
    private static readonly HashSet<string> Feeds = new(StringComparer.OrdinalIgnoreCase)
    {
        "top", "fresh", "rising"
    };

    private static readonly HashSet<string> Tags = new(StringComparer.OrdinalIgnoreCase)
    {
        "javascript", "dotnet", "csharp", "python", "webdev", "security", "devops", "programming"
    };

    public async Task<PagedResult<DevArticleDto>> ListAsync(DevQuery query, CancellationToken ct = default)
    {
        var feed = Feeds.Contains(query.Feed) ? query.Feed.Trim().ToLowerInvariant() : "top";
        var tag = Tags.Contains(query.Tag ?? "") ? query.Tag!.Trim().ToLowerInvariant() : null;
        var search = FeedLink.Clip(query.Search, 80);
        var pageSize = Math.Clamp(query.PageSize <= 0 ? 8 : query.PageSize, 1, 20);
        var page = Math.Max(1, query.Page);
        var key = $"dev:{feed}:{tag ?? "-"}:{page}:{pageSize}:{search.ToLowerInvariant()}";

        if (!query.Refresh && cache.TryGetValue(key, out PagedResult<DevArticleDto>? cached) && cached is not null)
        {
            return cached;
        }

        var client = http.CreateClient("Dev");
        try
        {
            var url = BuildUrl(feed, tag, search, page, pageSize);
            var payload = await client.GetFromJsonAsync<DevArticle[]>(url, ct) ?? [];
            var items = payload
                .Select((article, index) => Map(article, (page - 1) * pageSize + index + 1))
                .Where(article => article is not null)
                .Cast<DevArticleDto>()
                .ToList();
            var hasMore = items.Count == pageSize;
            var result = new PagedResult<DevArticleDto>
            {
                Items = items,
                Page = page,
                PageSize = pageSize,
                TotalCount = (page - 1) * pageSize + items.Count + (hasMore ? pageSize : 0)
            };
            cache.Set(key, result, TimeSpan.FromMinutes(2));
            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or NotSupportedException)
        {
            throw new InvalidOperationException("DEV could not be loaded.", ex);
        }
    }

    private static string BuildUrl(string feed, string? tag, string search, int page, int pageSize)
    {
        if (!string.IsNullOrWhiteSpace(search))
        {
            return $"articles/search?q={Uri.EscapeDataString(search)}&per_page={pageSize}&page={page}";
        }

        var parts = new List<string> { $"per_page={pageSize}", $"page={page}" };
        if (tag is not null)
        {
            parts.Add($"tag={Uri.EscapeDataString(tag)}");
        }

        if (feed == "top")
        {
            parts.Add("top=7");
        }
        else
        {
            parts.Add($"state={feed}");
        }

        return "articles?" + string.Join("&", parts);
    }

    private static DevArticleDto? Map(DevArticle article, int rank)
    {
        if (article.Id <= 0 || string.IsNullOrWhiteSpace(article.Title) || string.IsNullOrWhiteSpace(article.Url))
        {
            return null;
        }

        var (href, _) = FeedLink.Resolve(article.Url, article.Url);
        if (!href.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return new DevArticleDto
        {
            Id = article.Id,
            Rank = rank,
            Title = article.Title.Trim(),
            Href = href,
            By = string.IsNullOrWhiteSpace(article.User?.Name) ? article.User?.Username : article.User.Name,
            Reactions = article.PublicReactionsCount,
            Comments = article.CommentsCount,
            ReadingMinutes = article.ReadingTimeMinutes,
            PostedAt = article.PublishedAt ?? DateTimeOffset.UtcNow,
            Tags = ReadTags(article.TagList)
        };
    }

    private static IReadOnlyList<string> ReadTags(JsonElement tags)
    {
        if (tags.ValueKind == JsonValueKind.Array)
        {
            return tags.EnumerateArray()
                .Select(item => item.GetString())
                .Where(tag => !string.IsNullOrWhiteSpace(tag))
                .Select(tag => tag!.Trim())
                .Take(4)
                .ToList();
        }

        if (tags.ValueKind == JsonValueKind.String)
        {
            return (tags.GetString() ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Take(4)
                .ToList();
        }

        return [];
    }

    private sealed class DevArticle
    {
        public int Id { get; set; }
        public string? Title { get; set; }
        public string? Url { get; set; }
        [JsonPropertyName("published_at")]
        public DateTimeOffset? PublishedAt { get; set; }
        [JsonPropertyName("public_reactions_count")]
        public int PublicReactionsCount { get; set; }
        [JsonPropertyName("comments_count")]
        public int CommentsCount { get; set; }
        [JsonPropertyName("reading_time_minutes")]
        public int ReadingTimeMinutes { get; set; }
        [JsonPropertyName("tag_list")]
        public JsonElement TagList { get; set; }
        public DevUser? User { get; set; }
    }

    private sealed class DevUser
    {
        public string? Name { get; set; }
        public string? Username { get; set; }
    }
}
