using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class NoteComment : Entity
{
    public Guid NoteId { get; set; }
    public Note? Note { get; set; }
    public Guid? ParentId { get; set; }
    public string AuthorId { get; set; } = string.Empty;
    public string AuthorName { get; set; } = string.Empty;
    public string BlockId { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset? ResolvedAt { get; set; }
}
