using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Dtos;

namespace NoteValut.Infrastructure.Services;

public sealed class WeatherService(IHttpClientFactory http, IMemoryCache cache) : IWeatherService
{
    public const double DefaultLatitude = 48.1486;
    public const double DefaultLongitude = 17.1077;
    public const string DefaultPlace = "Bratislava";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<IReadOnlyList<WeatherPlaceDto>> SearchAsync(WeatherSearchQuery query, CancellationToken ct = default)
    {
        var name = Clean(query.Query, 80);
        if (name.Length < 2)
        {
            return [];
        }

        var language = Language(query.Language);
        return await LookupPlacesAsync(name, language, refresh: false, ct);
    }

    public async Task<WeatherForecastDto> GetAsync(WeatherQuery query, CancellationToken ct = default)
    {
        var language = Language(query.Language);
        var placeName = Clean(query.Place, 80);
        WeatherPlaceDto place;

        if (query.Latitude is { } lat || query.Longitude is { } lon)
        {
            if (query.Latitude is not { } latitude || query.Longitude is not { } longitude || !Valid(latitude, longitude))
            {
                throw new InvalidOperationException("Weather request is not valid.");
            }

            var label = string.IsNullOrWhiteSpace(placeName) ? DefaultPlace : placeName;
            place = new WeatherPlaceDto
            {
                Name = label,
                Label = label,
                Latitude = latitude,
                Longitude = longitude
            };
        }
        else if (!string.IsNullOrWhiteSpace(placeName)
            && !placeName.Equals(DefaultPlace, StringComparison.OrdinalIgnoreCase))
        {
            var matches = await LookupPlacesAsync(placeName, language, query.Refresh, ct);
            place = matches.FirstOrDefault()
                ?? throw new InvalidOperationException("That place could not be found.");
        }
        else
        {
            place = new WeatherPlaceDto
            {
                Name = DefaultPlace,
                Label = DefaultPlace,
                Country = language == "sk" ? "Slovensko" : "Slovakia",
                Latitude = DefaultLatitude,
                Longitude = DefaultLongitude
            };
        }

        return await ForecastAsync(place, query.Refresh, ct);
    }

    private async Task<IReadOnlyList<WeatherPlaceDto>> LookupPlacesAsync(string name, string language, bool refresh, CancellationToken ct)
    {
        var key = $"wxg:{language}:{name.ToLowerInvariant()}";
        if (!refresh && cache.TryGetValue(key, out IReadOnlyList<WeatherPlaceDto>? cached) && cached is not null)
        {
            return cached;
        }

        var client = http.CreateClient("WeatherGeocode");
        try
        {
            var url = $"v1/search?name={Uri.EscapeDataString(name)}&count=6&language={language}&format=json";
            using var response = await client.GetAsync(url, ct);
            response.EnsureSuccessStatusCode();
            var payload = await response.Content.ReadFromJsonAsync<GeoResponse>(Json, ct) ?? new GeoResponse();
            if (payload.Error)
            {
                throw new InvalidOperationException("Weather could not be loaded.");
            }

            var places = (payload.Results ?? [])
                .Select(MapPlace)
                .Where(place => place is not null)
                .Cast<WeatherPlaceDto>()
                .GroupBy(place => $"{place.Latitude:F3}:{place.Longitude:F3}", StringComparer.Ordinal)
                .Select(group => group.First())
                .Take(6)
                .ToList();
            cache.Set(key, places, TimeSpan.FromHours(1));
            return places;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            throw new InvalidOperationException("Weather could not be loaded.", ex);
        }
    }

    private async Task<WeatherForecastDto> ForecastAsync(WeatherPlaceDto place, bool refresh, CancellationToken ct)
    {
        var key = $"wx:{place.Latitude:F3}:{place.Longitude:F3}";
        if (!refresh && cache.TryGetValue(key, out WeatherForecastDto? cached) && cached is not null)
        {
            return new WeatherForecastDto
            {
                Place = place.Name,
                Label = place.Label,
                Latitude = cached.Latitude,
                Longitude = cached.Longitude,
                Timezone = cached.Timezone,
                ObservedAt = cached.ObservedAt,
                Temperature = cached.Temperature,
                Apparent = cached.Apparent,
                Humidity = cached.Humidity,
                WindKmh = cached.WindKmh,
                WeatherCode = cached.WeatherCode,
                IsDay = cached.IsDay,
                Days = cached.Days
            };
        }

        var client = http.CreateClient("Weather");
        try
        {
            var lat = place.Latitude.ToString("0.###", CultureInfo.InvariantCulture);
            var lon = place.Longitude.ToString("0.###", CultureInfo.InvariantCulture);
            var url =
                $"v1/forecast?latitude={lat}&longitude={lon}" +
                "&current=temperature_2m,relative_humidity_2m,apparent_temperature,weather_code,wind_speed_10m,is_day" +
                "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max" +
                "&forecast_days=5&timezone=auto&wind_speed_unit=kmh&temperature_unit=celsius";
            using var response = await client.GetAsync(url, ct);
            response.EnsureSuccessStatusCode();
            var payload = await response.Content.ReadFromJsonAsync<ForecastResponse>(Json, ct)
                ?? throw new InvalidOperationException("Weather could not be loaded.");
            if (payload.Error || payload.Current is null || payload.Daily is null)
            {
                throw new InvalidOperationException("Weather could not be loaded.");
            }

            var forecast = MapForecast(place, payload);
            cache.Set(key, forecast, TimeSpan.FromMinutes(10));
            return forecast;
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException or FormatException)
        {
            throw new InvalidOperationException("Weather could not be loaded.", ex);
        }
    }

    private static WeatherForecastDto MapForecast(WeatherPlaceDto place, ForecastResponse payload)
    {
        var current = payload.Current!;
        var daily = payload.Daily!;
        var dates = daily.Time ?? [];
        var codes = daily.WeatherCode ?? [];
        var highs = daily.High ?? [];
        var lows = daily.Low ?? [];
        var rain = daily.Precipitation ?? [];
        var count = new[] { dates.Count, codes.Count, highs.Count, lows.Count }.Min();
        if (count == 0 || !Finite(current.Temperature) || !Finite(current.Apparent) || !Finite(current.Wind))
        {
            throw new InvalidOperationException("Weather could not be loaded.");
        }

        var days = new List<WeatherDayDto>(count);
        for (var i = 0; i < count && days.Count < 5; i++)
        {
            if (!DateOnly.TryParse(dates[i], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                || !Finite(highs[i])
                || !Finite(lows[i]))
            {
                continue;
            }

            days.Add(new WeatherDayDto
            {
                Date = date,
                WeatherCode = codes[i],
                High = highs[i],
                Low = lows[i],
                PrecipitationChance = i < rain.Count ? rain[i] : null
            });
        }

        if (days.Count == 0)
        {
            throw new InvalidOperationException("Weather could not be loaded.");
        }

        var observed = DateTime.TryParse(current.Time, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : DateTime.UtcNow;

        return new WeatherForecastDto
        {
            Place = place.Name,
            Label = place.Label,
            Latitude = place.Latitude,
            Longitude = place.Longitude,
            Timezone = payload.Timezone,
            ObservedAt = observed,
            Temperature = current.Temperature,
            Apparent = current.Apparent,
            Humidity = Math.Clamp(current.Humidity, 0, 100),
            WindKmh = Math.Max(0, current.Wind),
            WeatherCode = current.WeatherCode,
            IsDay = current.IsDay == 1,
            Days = days
        };
    }

    private static WeatherPlaceDto? MapPlace(GeoPlace? place)
    {
        if (place is null || string.IsNullOrWhiteSpace(place.Name) || !Valid(place.Latitude, place.Longitude))
        {
            return null;
        }

        var name = Clean(place.Name, 80);
        var parts = new[] { name, Clean(place.Admin1, 60), Clean(place.Country, 60) }
            .Where(part => !string.IsNullOrWhiteSpace(part))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        return new WeatherPlaceDto
        {
            Name = name,
            Label = string.Join(", ", parts),
            Country = string.IsNullOrWhiteSpace(place.Country) ? null : Clean(place.Country, 60),
            Latitude = place.Latitude,
            Longitude = place.Longitude
        };
    }

    private static string Clean(string? value, int max)
    {
        var text = FeedLink.Clip(value, max);
        return text.Any(char.IsControl) ? "" : text;
    }

    private static string Language(string? value) =>
        string.Equals(value, "sk", StringComparison.OrdinalIgnoreCase) ? "sk" : "en";

    private static bool Valid(double latitude, double longitude) =>
        Finite(latitude) && Finite(longitude) && latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180;

    private static bool Finite(double value) => double.IsFinite(value);

    private sealed class GeoResponse
    {
        public bool Error { get; set; }
        public List<GeoPlace>? Results { get; set; }
    }

    private sealed class GeoPlace
    {
        public string? Name { get; set; }
        public string? Country { get; set; }
        public string? Admin1 { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }
    }

    private sealed class ForecastResponse
    {
        public bool Error { get; set; }
        public string? Timezone { get; set; }
        public CurrentBlock? Current { get; set; }
        public DailyBlock? Daily { get; set; }
    }

    private sealed class CurrentBlock
    {
        public string? Time { get; set; }

        [JsonPropertyName("temperature_2m")]
        public double Temperature { get; set; }

        [JsonPropertyName("apparent_temperature")]
        public double Apparent { get; set; }

        [JsonPropertyName("relative_humidity_2m")]
        public int Humidity { get; set; }

        [JsonPropertyName("weather_code")]
        public int WeatherCode { get; set; }

        [JsonPropertyName("wind_speed_10m")]
        public double Wind { get; set; }

        [JsonPropertyName("is_day")]
        public int IsDay { get; set; }
    }

    private sealed class DailyBlock
    {
        public List<string>? Time { get; set; }

        [JsonPropertyName("weather_code")]
        public List<int>? WeatherCode { get; set; }

        [JsonPropertyName("temperature_2m_max")]
        public List<double>? High { get; set; }

        [JsonPropertyName("temperature_2m_min")]
        public List<double>? Low { get; set; }

        [JsonPropertyName("precipitation_probability_max")]
        public List<int?>? Precipitation { get; set; }
    }
}
