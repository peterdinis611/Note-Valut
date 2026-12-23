using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class NoteRevision : Entity
{
    public Guid NoteId { get; set; }
    public Note? Note { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
}
