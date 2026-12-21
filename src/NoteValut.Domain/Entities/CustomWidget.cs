using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class CustomWidget : Entity
{
    public string Name { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string? Replaces { get; set; }
    public bool Enabled { get; set; } = true;
    public bool Compiled { get; set; }
}
