using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class CalendarEvent : Entity
{
    public string Title { get; set; } = string.Empty;
    public DateTimeOffset Start { get; set; }
    public DateTimeOffset End { get; set; }
    public string? Description { get; set; }
    public int? ReminderMinutesBefore { get; set; }
    public DateTimeOffset? ReminderFiredAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? TaskId { get; set; }
    public Guid? NoteId { get; set; }
    public PlannerTask? Task { get; set; }
    public Note? Note { get; set; }
    public ICollection<EventTag> EventTags { get; set; } = new List<EventTag>();
}
