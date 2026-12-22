using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class NoteTemplate : Entity
{
    public string Title { get; set; } = string.Empty;
    public string? Summary { get; set; }
    public string Category { get; set; } = "custom";
    public string Content { get; set; } = string.Empty;
    public string SearchText { get; set; } = string.Empty;
}
