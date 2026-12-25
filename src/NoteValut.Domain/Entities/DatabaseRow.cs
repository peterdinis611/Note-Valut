namespace NoteValut.Domain.Entities;

public class DatabaseRow
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DatabaseId { get; set; }
    public VaultDatabase? Database { get; set; }
    public string Title { get; set; } = string.Empty;
    public string ValuesJson { get; set; } = "{}";
    public string Content { get; set; } = "<p></p>";
    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<DatabaseRowComment> Comments { get; set; } = new List<DatabaseRowComment>();
}
