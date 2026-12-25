using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class DatabaseRowComment : Entity
{
    public Guid DatabaseId { get; set; }
    public Guid RowId { get; set; }
    public DatabaseRow? Row { get; set; }
    public Guid? ParentId { get; set; }
    public string AuthorId { get; set; } = string.Empty;
    public string AuthorName { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset? ResolvedAt { get; set; }
}
