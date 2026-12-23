using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class ReminderNotice : Entity
{
    public string Kind { get; set; } = string.Empty;
    public Guid TargetId { get; set; }
    public string Title { get; set; } = string.Empty;
    public DateTimeOffset DueAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}
