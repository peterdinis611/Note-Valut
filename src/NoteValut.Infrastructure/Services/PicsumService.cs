using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;

namespace NoteValut.Infrastructure.Services;

public sealed class PicsumService(IHttpClientFactory http, IMemoryCache cache) : IPicsumService
{
    public async Task<PagedResult<PicsumPhotoDto>> ListAsync(PicsumQuery query, CancellationToken ct = default)
    {
        var pageSize = Math.Clamp(query.PageSize <= 0 ? 6 : query.PageSize, 1, 12);
        var page = Math.Max(1, query.Page);
        var key = $"picsum:{page}:{pageSize}:{query.Grayscale}";

        if (!query.Refresh && cache.TryGetValue(key, out PagedResult<PicsumPhotoDto>? cached) && cached is not null)
        {
            return cached;
        }

        var client = http.CreateClient("Picsum");
        try
        {
            var payload = await client.GetFromJsonAsync<PicsumItem[]>($"v2/list?page={page}&limit={pageSize}", ct) ?? [];
            var items = payload
                .Select(item => Map(item, query.Grayscale))
                .Where(item => item is not null)
                .Cast<PicsumPhotoDto>()
                .ToList();
            var hasMore = payload.Length == pageSize;
            var result = new PagedResult<PicsumPhotoDto>
            {
                Items = items,
                Page = page,
                PageSize = pageSize,
                TotalCount = (page - 1) * pageSize + items.Count + (hasMore ? pageSize : 0)
            };
            cache.Set(key, result, TimeSpan.FromMinutes(10));
            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or NotSupportedException or System.Text.Json.JsonException)
        {
            throw new InvalidOperationException("Lorem Picsum could not be loaded.", ex);
        }
    }

    private static PicsumPhotoDto? Map(PicsumItem item, bool grayscale)
    {
        if (string.IsNullOrWhiteSpace(item.Id) || !item.Id.All(char.IsAsciiDigit))
        {
            return null;
        }

        var (href, _) = FeedLink.Resolve(item.Url, $"https://picsum.photos/id/{item.Id}/info");
        var thumb = $"https://picsum.photos/id/{item.Id}/640/420{(grayscale ? "?grayscale" : "")}";
        return new PicsumPhotoDto
        {
            Id = item.Id,
            Author = string.IsNullOrWhiteSpace(item.Author) ? "Lorem Picsum" : item.Author.Trim(),
            Width = item.Width,
            Height = item.Height,
            Thumb = thumb,
            Href = href
        };
    }

    private sealed class PicsumItem
    {
        public string? Id { get; set; }
        public string? Author { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public string? Url { get; set; }
        [JsonPropertyName("download_url")]
        public string? DownloadUrl { get; set; }
    }
}
