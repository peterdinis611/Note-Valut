using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class ClockifyTimeLog : Entity
{
    public Guid TaskId { get; set; }
    public string ClockifyEntryId { get; set; } = string.Empty;
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public int Minutes { get; set; }
}
