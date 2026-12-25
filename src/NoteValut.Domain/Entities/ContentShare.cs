namespace NoteValut.Domain.Entities;

public class ContentShare
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string OwnerId { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public Guid ItemId { get; set; }
    public string Role { get; set; } = string.Empty;
    public bool CanEdit { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
