using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using NoteValut.Application.Dtos;
using NoteValut.Infrastructure.Services;

namespace NoteValut.Infrastructure.Tests;

public class WeatherServiceTests
{
    private const string Geo = """
        {
          "results": [
            {
              "name": "Košice",
              "latitude": 48.71395,
              "longitude": 21.25808,
              "country": "Slovakia",
              "admin1": "Košice Region"
            },
            {
              "name": "Broken",
              "latitude": 120,
              "longitude": 21
            }
          ]
        }
        """;

    private const string Forecast = """
        {
          "timezone": "Europe/Bratislava",
          "current": {
            "time": "2026-12-22T17:00",
            "temperature_2m": 2.4,
            "relative_humidity_2m": 81,
            "apparent_temperature": -0.6,
            "weather_code": 3,
            "wind_speed_10m": 14.2,
            "is_day": 0
          },
          "daily": {
            "time": ["2026-12-22", "2026-12-23", "2026-12-24", "2026-12-25", "2026-12-26"],
            "weather_code": [3, 61, 71, 0, 2],
            "temperature_2m_max": [4.1, 3.2, 1.0, 0.4, 2.2],
            "temperature_2m_min": [-1.2, -2.0, -3.4, -4.1, -1.8],
            "precipitation_probability_max": [20, 70, 80, 10, 15]
          }
        }
        """;

    [Fact]
    public async Task Default_forecast_uses_bratislava()
    {
        var service = Create();
        var forecast = await service.GetAsync(new WeatherQuery { Refresh = true });

        Assert.Equal("Bratislava", forecast.Place);
        Assert.Equal(48.1486, forecast.Latitude, 3);
        Assert.Equal(2.4, forecast.Temperature);
        Assert.False(forecast.IsDay);
        Assert.Equal(5, forecast.Days.Count);
        Assert.Equal(new DateOnly(2026, 12, 22), forecast.Days[0].Date);
        Assert.Equal(70, forecast.Days[1].PrecipitationChance);
    }

    [Fact]
    public async Task Search_keeps_valid_places()
    {
        var service = Create();
        var places = await service.SearchAsync(new WeatherSearchQuery { Query = "Kosice", Language = "sk" });

        Assert.Single(places);
        Assert.Equal("Košice", places[0].Name);
        Assert.Contains("Slovakia", places[0].Label);
    }

    [Fact]
    public async Task Named_place_is_geocoded_before_forecast()
    {
        var service = Create();
        var forecast = await service.GetAsync(new WeatherQuery { Place = "Kosice", Language = "sk", Refresh = true });

        Assert.Equal("Košice", forecast.Place);
        Assert.Equal(48.71395, forecast.Latitude, 3);
    }

    [Fact]
    public async Task Invalid_coordinates_are_rejected()
    {
        var service = Create();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.GetAsync(new WeatherQuery { Latitude = 120, Longitude = 17 }));
        Assert.Equal("Weather request is not valid.", error.Message);
    }

    [Fact]
    public async Task Missing_place_surfaces_a_stable_error()
    {
        var service = Create(geo: """{ "results": [] }""");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.GetAsync(new WeatherQuery { Place = "Nowhere", Refresh = true }));
        Assert.Equal("That place could not be found.", error.Message);
    }

    [Fact]
    public async Task Broken_forecast_surfaces_a_stable_error()
    {
        var service = Create(forecast: "not-json");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.GetAsync(new WeatherQuery { Refresh = true }));
        Assert.Equal("Weather could not be loaded.", error.Message);
    }

    private static WeatherService Create(string? geo = null, string? forecast = null)
    {
        var handler = new StubHandler(geo ?? Geo, forecast ?? Forecast);
        var geocode = new HttpClient(handler) { BaseAddress = new Uri("https://geocoding-api.open-meteo.com/") };
        var weather = new HttpClient(handler) { BaseAddress = new Uri("https://api.open-meteo.com/") };
        return new WeatherService(new StubFactory(geocode, weather), new MemoryCache(new MemoryCacheOptions()));
    }

    private sealed class StubFactory(HttpClient geocode, HttpClient weather) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => name == "WeatherGeocode" ? geocode : weather;
    }

    private sealed class StubHandler(string geo, string forecast) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var geocoding = request.RequestUri?.Host.Contains("geocoding", StringComparison.OrdinalIgnoreCase) == true;
            var body = geocoding ? geo : forecast;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }
}
