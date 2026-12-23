using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Application.Validation;
using NoteValut.Domain.Entities;
using NoteValut.Domain.Enums;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Validation;

namespace NoteValut.Infrastructure.Services;

public sealed class TripService(NoteValutDbContext db, RequestGuard validation) : ITripService
{
    public async Task<IReadOnlyList<TripListItemDto>> ListAsync(string userId, CancellationToken ct = default)
    {
        var trips = await db.Trips
            .AsNoTracking()
            .Where(trip => trip.UserId == userId)
            .Select(trip => new TripListItemDto(
                trip.Id,
                trip.Title,
                trip.Destination,
                trip.StartDate,
                trip.EndDate,
                trip.Status,
                trip.Stops.Count,
                trip.PackItems.Count(item => item.Packed),
                trip.PackItems.Count))
            .ToListAsync(ct);

        return trips
            .OrderBy(trip => trip.StartDate)
            .ThenBy(trip => trip.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<TripDto?> GetAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var trip = await LoadAsync(userId, id, tracking: false, ct);
        return trip is null ? null : Map(trip);
    }

    public async Task<TripDto> CreateAsync(string userId, CreateTripRequest request, CancellationToken ct = default)
    {
        validation.Check(request);
        var count = await db.Trips.CountAsync(trip => trip.UserId == userId, ct);
        if (count >= PlannerRules.TripCountMax)
        {
            throw new ValidationException($"You can keep at most {PlannerRules.TripCountMax} trips.");
        }

        var trip = new Trip
        {
            UserId = userId,
            Title = PlannerRules.RequireTitle(request.Title),
            Destination = TripRules.RequireDestination(request.Destination),
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            Status = TripStatus.Planning,
            Summary = TripRules.OptionalText(request.Summary)
        };
        db.Trips.Add(trip);
        await db.SaveChangesAsync(ct);
        return Map(trip);
    }

    public async Task<TripDto?> UpdateAsync(string userId, Guid id, UpdateTripRequest request, CancellationToken ct = default)
    {
        validation.Check(request);
        var trip = await LoadAsync(userId, id, tracking: true, ct);
        if (trip is null)
        {
            return null;
        }

        if (trip.Stops.Any(stop => stop.Date < request.StartDate || stop.Date > request.EndDate))
        {
            throw new ValidationException("Move or remove stops that fall outside the new dates.");
        }

        trip.Title = PlannerRules.RequireTitle(request.Title);
        trip.Destination = TripRules.RequireDestination(request.Destination);
        trip.StartDate = request.StartDate;
        trip.EndDate = request.EndDate;
        trip.Status = request.Status;
        trip.Summary = TripRules.OptionalText(request.Summary);
        trip.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(trip);
    }

    public async Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var trip = await db.Trips.FirstOrDefaultAsync(item => item.UserId == userId && item.Id == id, ct);
        if (trip is null)
        {
            return false;
        }

        trip.DeletedAt = DateTimeOffset.UtcNow;
        trip.UpdatedAt = trip.DeletedAt.Value;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<TripDto?> AddStopAsync(string userId, Guid tripId, SaveTripStopRequest request, CancellationToken ct = default)
    {
        validation.Check(request);
        var trip = await LoadAsync(userId, tripId, tracking: true, ct);
        if (trip is null)
        {
            return null;
        }

        EnsureStopDate(trip, request.Date);
        if (trip.Stops.Count >= PlannerRules.StopCountMax)
        {
            throw new ValidationException($"A trip can have at most {PlannerRules.StopCountMax} stops.");
        }

        db.TripStops.Add(new TripStop
        {
            TripId = trip.Id,
            Date = request.Date,
            Time = request.Time,
            Place = TripRules.RequirePlace(request.Place),
            Detail = TripRules.OptionalText(request.Detail),
            SortOrder = trip.Stops.Count == 0 ? 0 : trip.Stops.Max(stop => stop.SortOrder) + 1
        });
        trip.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(await LoadAsync(userId, tripId, tracking: false, ct) ?? trip);
    }

    public async Task<TripDto?> UpdateStopAsync(string userId, Guid tripId, Guid stopId, SaveTripStopRequest request, CancellationToken ct = default)
    {
        validation.Check(request);
        var trip = await LoadAsync(userId, tripId, tracking: true, ct);
        var stop = trip?.Stops.FirstOrDefault(item => item.Id == stopId);
        if (trip is null || stop is null)
        {
            return null;
        }

        EnsureStopDate(trip, request.Date);
        stop.Date = request.Date;
        stop.Time = request.Time;
        stop.Place = TripRules.RequirePlace(request.Place);
        stop.Detail = TripRules.OptionalText(request.Detail);
        trip.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(trip);
    }

    public async Task<TripDto?> DeleteStopAsync(string userId, Guid tripId, Guid stopId, CancellationToken ct = default)
    {
        var trip = await LoadAsync(userId, tripId, tracking: true, ct);
        var stop = trip?.Stops.FirstOrDefault(item => item.Id == stopId);
        if (trip is null || stop is null)
        {
            return null;
        }

        db.TripStops.Remove(stop);
        trip.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(await LoadAsync(userId, tripId, tracking: false, ct) ?? trip);
    }

    public async Task<TripDto?> AddPackItemAsync(string userId, Guid tripId, SaveTripPackRequest request, CancellationToken ct = default)
    {
        validation.Check(request);
        var trip = await LoadAsync(userId, tripId, tracking: true, ct);
        if (trip is null)
        {
            return null;
        }

        if (trip.PackItems.Count >= PlannerRules.PackCountMax)
        {
            throw new ValidationException($"A packing list can have at most {PlannerRules.PackCountMax} items.");
        }

        db.TripPackItems.Add(new TripPackItem
        {
            TripId = trip.Id,
            Label = TripRules.RequirePackLabel(request.Label),
            Packed = request.Packed,
            SortOrder = trip.PackItems.Count == 0 ? 0 : trip.PackItems.Max(item => item.SortOrder) + 1
        });
        trip.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(await LoadAsync(userId, tripId, tracking: false, ct) ?? trip);
    }

    public async Task<TripDto?> UpdatePackItemAsync(string userId, Guid tripId, Guid itemId, SaveTripPackRequest request, CancellationToken ct = default)
    {
        validation.Check(request);
        var trip = await LoadAsync(userId, tripId, tracking: true, ct);
        var item = trip?.PackItems.FirstOrDefault(row => row.Id == itemId);
        if (trip is null || item is null)
        {
            return null;
        }

        item.Label = TripRules.RequirePackLabel(request.Label);
        item.Packed = request.Packed;
        trip.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(trip);
    }

    public async Task<TripDto?> DeletePackItemAsync(string userId, Guid tripId, Guid itemId, CancellationToken ct = default)
    {
        var trip = await LoadAsync(userId, tripId, tracking: true, ct);
        var item = trip?.PackItems.FirstOrDefault(row => row.Id == itemId);
        if (trip is null || item is null)
        {
            return null;
        }

        db.TripPackItems.Remove(item);
        trip.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(await LoadAsync(userId, tripId, tracking: false, ct) ?? trip);
    }

    private async Task<Trip?> LoadAsync(string userId, Guid id, bool tracking, CancellationToken ct)
    {
        var query = tracking ? db.Trips.AsQueryable() : db.Trips.AsNoTracking();
        return await query
            .Include(trip => trip.Stops)
            .Include(trip => trip.PackItems)
            .FirstOrDefaultAsync(trip => trip.UserId == userId && trip.Id == id, ct);
    }

    private static void EnsureStopDate(Trip trip, DateOnly date)
    {
        if (date < trip.StartDate || date > trip.EndDate)
        {
            throw new ValidationException("A stop has to fall inside the trip dates.");
        }
    }

    internal static TripDto Map(Trip trip) =>
        new(
            trip.Id,
            trip.Title,
            trip.Destination,
            trip.StartDate,
            trip.EndDate,
            trip.Status,
            trip.Summary,
            trip.Stops
                .OrderBy(stop => stop.Date)
                .ThenBy(stop => stop.Time ?? TimeOnly.MaxValue)
                .ThenBy(stop => stop.SortOrder)
                .Select(stop => new TripStopDto(stop.Id, stop.Date, stop.Time, stop.Place, stop.Detail, stop.SortOrder))
                .ToList(),
            trip.PackItems
                .OrderBy(item => item.SortOrder)
                .ThenBy(item => item.Label, StringComparer.CurrentCultureIgnoreCase)
                .Select(item => new TripPackItemDto(item.Id, item.Label, item.Packed, item.SortOrder))
                .ToList());
}
