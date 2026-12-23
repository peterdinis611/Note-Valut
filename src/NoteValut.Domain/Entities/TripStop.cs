namespace NoteValut.Domain.Entities;

public class TripStop
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TripId { get; set; }
    public DateOnly Date { get; set; }
    public TimeOnly? Time { get; set; }
    public string Place { get; set; } = string.Empty;
    public string? Detail { get; set; }
    public int SortOrder { get; set; }
    public Trip? Trip { get; set; }
}
