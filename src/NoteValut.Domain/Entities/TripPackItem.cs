namespace NoteValut.Domain.Entities;

public class TripPackItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TripId { get; set; }
    public string Label { get; set; } = string.Empty;
    public bool Packed { get; set; }
    public int SortOrder { get; set; }
    public Trip? Trip { get; set; }
}
