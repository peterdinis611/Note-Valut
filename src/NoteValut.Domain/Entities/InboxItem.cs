using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class InboxItem : Entity
{
    public string Kind { get; set; } = "comment";
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string Href { get; set; } = "/";
    public DateTimeOffset? ReadAt { get; set; }
}
