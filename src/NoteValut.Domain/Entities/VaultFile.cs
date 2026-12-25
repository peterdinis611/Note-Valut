using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class VaultFile : Entity
{
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public long Size { get; set; }
}
