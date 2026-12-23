using NoteValut.Domain.Common;
using NoteValut.Domain.Enums;

namespace NoteValut.Domain.Entities;

public class Trip : Entity
{
    public string Title { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public TripStatus Status { get; set; } = TripStatus.Planning;
    public string? Summary { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public ICollection<TripStop> Stops { get; set; } = new List<TripStop>();
    public ICollection<TripPackItem> PackItems { get; set; } = new List<TripPackItem>();
}
