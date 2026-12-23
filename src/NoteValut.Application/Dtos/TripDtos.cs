using NoteValut.Domain.Enums;

namespace NoteValut.Application.Dtos;

public sealed record TripListItemDto(
    Guid Id,
    string Title,
    string Destination,
    DateOnly StartDate,
    DateOnly EndDate,
    TripStatus Status,
    int StopCount,
    int PackedCount,
    int PackCount);

public sealed record TripStopDto(
    Guid Id,
    DateOnly Date,
    TimeOnly? Time,
    string Place,
    string? Detail,
    int SortOrder);

public sealed record TripPackItemDto(
    Guid Id,
    string Label,
    bool Packed,
    int SortOrder);

public sealed record TripDto(
    Guid Id,
    string Title,
    string Destination,
    DateOnly StartDate,
    DateOnly EndDate,
    TripStatus Status,
    string? Summary,
    IReadOnlyList<TripStopDto> Stops,
    IReadOnlyList<TripPackItemDto> PackItems);

public sealed record CreateTripRequest(
    string Title,
    string Destination,
    DateOnly StartDate,
    DateOnly EndDate,
    string? Summary);

public sealed record UpdateTripRequest(
    string Title,
    string Destination,
    DateOnly StartDate,
    DateOnly EndDate,
    TripStatus Status,
    string? Summary);

public sealed record SaveTripStopRequest(
    DateOnly Date,
    TimeOnly? Time,
    string Place,
    string? Detail);

public sealed record SaveTripPackRequest(
    string Label,
    bool Packed);
