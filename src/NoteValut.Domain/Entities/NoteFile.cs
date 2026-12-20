using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class NoteFile : Entity
{
    public Guid NoteId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public long Size { get; set; }
    public string Kind { get; set; } = "file";
    public Note? Note { get; set; }
}
