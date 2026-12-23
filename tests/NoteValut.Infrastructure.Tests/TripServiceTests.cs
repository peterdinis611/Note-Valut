using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Enums;

namespace NoteValut.Infrastructure.Tests;

public class TripServiceTests : IAsyncLifetime
{
    private readonly InfraHost _host = new();

    public Task InitializeAsync() => _host.InitializeAsync();

    public Task DisposeAsync() => _host.DisposeAsync().AsTask();

    [Fact]
    public async Task Trip_keeps_stops_and_packing_until_trash()
    {
        using var scope = _host.Services.CreateScope();
        var trips = scope.ServiceProvider.GetRequiredService<ITripService>();
        var trash = scope.ServiceProvider.GetRequiredService<ITrashService>();
        var search = scope.ServiceProvider.GetRequiredService<ISearchService>();

        var created = await trips.CreateAsync("user-trip", new CreateTripRequest(
            "Weekend away",
            "Lisbon",
            new DateOnly(2026, 12, 24),
            new DateOnly(2026, 12, 26),
            "Tram 28"));

        var withStop = await trips.AddStopAsync("user-trip", created.Id, new SaveTripStopRequest(
            new DateOnly(2026, 12, 24),
            new TimeOnly(9, 30),
            "Belém",
            "Pastéis"));
        Assert.NotNull(withStop);
        Assert.Single(withStop.Stops);

        var packed = await trips.AddPackItemAsync("user-trip", created.Id, new SaveTripPackRequest("Charger", false));
        Assert.NotNull(packed);
        packed = await trips.UpdatePackItemAsync("user-trip", created.Id, packed.PackItems[0].Id, new SaveTripPackRequest("Charger", true));
        Assert.True(packed!.PackItems[0].Packed);

        var hits = await search.SearchAsync("user-trip", new SearchQuery { Term = "Lisbon", Limit = 12 });
        Assert.Contains(hits, hit => hit.Kind == "trip" && hit.Id == created.Id);

        Assert.True(await trips.DeleteAsync("user-trip", created.Id));
        Assert.Null(await trips.GetAsync("user-trip", created.Id));
        Assert.Contains(await trash.ListAsync("user-trip"), item => item.Kind == "trip" && item.Id == created.Id);

        Assert.True(await trash.RestoreAsync("user-trip", "trip", created.Id));
        var restored = await trips.GetAsync("user-trip", created.Id);
        Assert.NotNull(restored);
        Assert.Equal("Belém", Assert.Single(restored.Stops).Place);
        Assert.True(Assert.Single(restored.PackItems).Packed);

        Assert.True(await trips.DeleteAsync("user-trip", created.Id));
        Assert.True(await trash.PurgeAsync("user-trip", "trip", created.Id));
        Assert.Empty(await trash.ListAsync("user-trip"));
    }

    [Fact]
    public async Task Stop_outside_the_trip_dates_is_rejected()
    {
        using var scope = _host.Services.CreateScope();
        var trips = scope.ServiceProvider.GetRequiredService<ITripService>();
        var created = await trips.CreateAsync("user-trip-dates", new CreateTripRequest(
            "Short hop",
            "Brno",
            new DateOnly(2026, 12, 24),
            new DateOnly(2026, 12, 25),
            null));

        var error = await Assert.ThrowsAsync<ValidationException>(() => trips.AddStopAsync(
            "user-trip-dates",
            created.Id,
            new SaveTripStopRequest(new DateOnly(2026, 12, 28), null, "Špilberk", null)));
        Assert.Equal("A stop has to fall inside the trip dates.", error.Message);
    }

    [Fact]
    public async Task Trip_end_cannot_precede_start()
    {
        using var scope = _host.Services.CreateScope();
        var trips = scope.ServiceProvider.GetRequiredService<ITripService>();
        var error = await Assert.ThrowsAsync<ValidationException>(() => trips.CreateAsync(
            "user-trip-order",
            new CreateTripRequest("Backwards", "Košice", new DateOnly(2026, 12, 26), new DateOnly(2026, 12, 24), null)));
        Assert.Equal("The trip cannot end before it starts.", error.Message);
    }

    [Fact]
    public async Task Updating_dates_keeps_existing_stops_inside_the_range()
    {
        using var scope = _host.Services.CreateScope();
        var trips = scope.ServiceProvider.GetRequiredService<ITripService>();
        var created = await trips.CreateAsync("user-trip-range", new CreateTripRequest(
            "Range",
            "Žilina",
            new DateOnly(2026, 12, 24),
            new DateOnly(2026, 12, 27),
            null));
        await trips.AddStopAsync("user-trip-range", created.Id, new SaveTripStopRequest(
            new DateOnly(2026, 12, 27), null, "Budatín", null));

        var error = await Assert.ThrowsAsync<ValidationException>(() => trips.UpdateAsync(
            "user-trip-range",
            created.Id,
            new UpdateTripRequest("Range", "Žilina", new DateOnly(2026, 12, 24), new DateOnly(2026, 12, 26), TripStatus.Planning, null)));
        Assert.Equal("Move or remove stops that fall outside the new dates.", error.Message);
    }
}
