using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class DatabaseRowTemplate : Entity
{
    public Guid DatabaseId { get; set; }
    public VaultDatabase? Database { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string ValuesJson { get; set; } = "{}";
    public string Content { get; set; } = "<p></p>";
}
