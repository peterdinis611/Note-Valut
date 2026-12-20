using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class Diagram : Entity
{
    public string Title { get; set; } = string.Empty;
    public string Graph { get; set; } = string.Empty;
}
