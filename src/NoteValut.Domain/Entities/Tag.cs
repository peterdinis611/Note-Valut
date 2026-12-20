using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class Tag : Entity
{
    public string Name { get; set; } = string.Empty;
    public string Color { get; set; } = "#9a3412";
    public ICollection<TaskTag> TaskTags { get; set; } = new List<TaskTag>();
    public ICollection<NoteTag> NoteTags { get; set; } = new List<NoteTag>();
    public ICollection<EventTag> EventTags { get; set; } = new List<EventTag>();
}
