namespace NoteValut.Domain.Entities;

public class DatabaseProperty
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DatabaseId { get; set; }
    public VaultDatabase? Database { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = "text";
    public string? Options { get; set; }
    public int SortOrder { get; set; }
}
