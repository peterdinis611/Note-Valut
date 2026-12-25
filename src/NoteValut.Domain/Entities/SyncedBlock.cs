using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class SyncedBlock : Entity
{
    public string Content { get; set; } = "<p></p>";
}
