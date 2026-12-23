using NoteValut.Application.Abstractions;
using NoteValut.Application.Dtos;

namespace NoteValut.Web.Api;

public static class TripApi
{
    public static IEndpointRouteBuilder MapTripApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/trips", async (ICurrentUser user, ITripService trips) =>
            Results.Ok(await trips.ListAsync(user.UserId)));

        api.MapPost("/trips", async (ICurrentUser user, ITripService trips, CreateTripRequest? request) =>
            Results.Ok(await trips.CreateAsync(user.UserId, Require(request))));

        api.MapGet("/trips/{id:guid}", async (Guid id, ICurrentUser user, ITripService trips) =>
        {
            var trip = await trips.GetAsync(user.UserId, id);
            return trip is null ? Results.NotFound(new { error = "That trip is gone." }) : Results.Ok(trip);
        });

        api.MapPut("/trips/{id:guid}", async (Guid id, ICurrentUser user, ITripService trips, UpdateTripRequest? request) =>
        {
            var updated = await trips.UpdateAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That trip is gone." }) : Results.Ok(updated);
        });

        api.MapDelete("/trips/{id:guid}", async (Guid id, ICurrentUser user, ITripService trips) =>
            await trips.DeleteAsync(user.UserId, id) ? Results.NoContent() : Results.NotFound(new { error = "That trip is gone." }));

        api.MapPost("/trips/{id:guid}/stops", async (Guid id, ICurrentUser user, ITripService trips, SaveTripStopRequest? request) =>
        {
            var updated = await trips.AddStopAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That trip is gone." }) : Results.Ok(updated);
        });

        api.MapPut("/trips/{id:guid}/stops/{stopId:guid}", async (Guid id, Guid stopId, ICurrentUser user, ITripService trips, SaveTripStopRequest? request) =>
        {
            var updated = await trips.UpdateStopAsync(user.UserId, id, stopId, Require(request));
            return updated is null ? Results.NotFound(new { error = "That stop is gone." }) : Results.Ok(updated);
        });

        api.MapDelete("/trips/{id:guid}/stops/{stopId:guid}", async (Guid id, Guid stopId, ICurrentUser user, ITripService trips) =>
        {
            var updated = await trips.DeleteStopAsync(user.UserId, id, stopId);
            return updated is null ? Results.NotFound(new { error = "That stop is gone." }) : Results.Ok(updated);
        });

        api.MapPost("/trips/{id:guid}/pack", async (Guid id, ICurrentUser user, ITripService trips, SaveTripPackRequest? request) =>
        {
            var updated = await trips.AddPackItemAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That trip is gone." }) : Results.Ok(updated);
        });

        api.MapPut("/trips/{id:guid}/pack/{itemId:guid}", async (Guid id, Guid itemId, ICurrentUser user, ITripService trips, SaveTripPackRequest? request) =>
        {
            var updated = await trips.UpdatePackItemAsync(user.UserId, id, itemId, Require(request));
            return updated is null ? Results.NotFound(new { error = "That packing item is gone." }) : Results.Ok(updated);
        });

        api.MapDelete("/trips/{id:guid}/pack/{itemId:guid}", async (Guid id, Guid itemId, ICurrentUser user, ITripService trips) =>
        {
            var updated = await trips.DeletePackItemAsync(user.UserId, id, itemId);
            return updated is null ? Results.NotFound(new { error = "That packing item is gone." }) : Results.Ok(updated);
        });

        return app;
    }

    private static T Require<T>(T? request) where T : class =>
        request ?? throw new NoteValut.Application.Common.ValidationException("The request is not valid.");
}
