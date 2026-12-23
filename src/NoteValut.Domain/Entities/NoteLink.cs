using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class NoteLink : Entity
{
    public Guid SourceId { get; set; }
    public Note? Source { get; set; }
    public Guid TargetId { get; set; }
    public Note? Target { get; set; }
    public string Label { get; set; } = string.Empty;
}
