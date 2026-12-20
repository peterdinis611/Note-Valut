namespace NoteValut.Domain.Entities;

public class EventTag
{
    public Guid EventId { get; set; }
    public Guid TagId { get; set; }
    public CalendarEvent? Event { get; set; }
    public Tag? Tag { get; set; }
}
