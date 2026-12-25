using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class VaultDatabase : Entity
{
    public string Title { get; set; } = string.Empty;
    public string View { get; set; } = "table";
    public string? Filter { get; set; }
    public string? SortKey { get; set; }
    public bool SortDesc { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public ICollection<DatabaseProperty> Properties { get; set; } = new List<DatabaseProperty>();
    public ICollection<DatabaseRow> Rows { get; set; } = new List<DatabaseRow>();
}
