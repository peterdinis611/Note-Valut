using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class DatabaseSavedView : Entity
{
    public Guid DatabaseId { get; set; }
    public VaultDatabase? Database { get; set; }
    public string Name { get; set; } = string.Empty;
    public string View { get; set; } = "table";
    public string? Filter { get; set; }
    public string? SortKey { get; set; }
    public bool SortDesc { get; set; }
}
