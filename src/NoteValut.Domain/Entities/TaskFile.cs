using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class TaskFile : Entity
{
    public Guid TaskId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public long Size { get; set; }
    public PlannerTask? Task { get; set; }
}
