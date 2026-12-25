using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class NoteComment : Entity
{
    public Guid NoteId { get; set; }
    public Note? Note { get; set; }
    public string BlockId { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
}
