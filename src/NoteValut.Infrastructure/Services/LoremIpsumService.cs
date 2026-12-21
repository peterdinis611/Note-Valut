using System.Net.Http.Json;
using Microsoft.Extensions.Caching.Memory;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Dtos;

namespace NoteValut.Infrastructure.Services;

public sealed class LoremIpsumService(IHttpClientFactory http, IMemoryCache cache) : ILoremIpsumService
{
    private static readonly HashSet<string> Lengths = new(StringComparer.OrdinalIgnoreCase)
    {
        "short", "medium", "long"
    };

    public async Task<LoremPassageDto> GenerateAsync(LoremQuery query, CancellationToken ct = default)
    {
        var length = Lengths.Contains(query.Length) ? query.Length.Trim().ToLowerInvariant() : "medium";
        var count = Math.Clamp(query.Count <= 0 ? 3 : query.Count, 1, 6);
        var key = $"lorem:{length}:{count}";

        if (!query.Refresh && cache.TryGetValue(key, out LoremPassageDto? cached) && cached is not null)
        {
            return cached;
        }

        var client = http.CreateClient("LoremIpsum");
        try
        {
            var url = $"api/v1/lorem?count={count}&format=json&length={Uri.EscapeDataString(length)}&start=1";
            var payload = await client.GetFromJsonAsync<string[]>(url, ct) ?? [];
            var paragraphs = payload
                .Select(item => item?.Trim() ?? "")
                .Where(item => item.Length > 0)
                .Take(count)
                .ToList();
            if (paragraphs.Count == 0)
            {
                throw new InvalidOperationException("Lorem Ipsum could not be loaded.");
            }

            var result = new LoremPassageDto
            {
                Length = length,
                Paragraphs = paragraphs,
                Words = paragraphs.Sum(item => item.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length)
            };
            cache.Set(key, result, TimeSpan.FromMinutes(query.Refresh ? 1 : 8));
            return result;
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or NotSupportedException or System.Text.Json.JsonException)
        {
            throw new InvalidOperationException("Lorem Ipsum could not be loaded.", ex);
        }
    }
}
