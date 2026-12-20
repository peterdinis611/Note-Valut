using NoteValut.Domain.Common;
using NoteValut.Domain.Enums;

namespace NoteValut.Domain.Entities;

public class Folder : Entity
{
    public string Name { get; set; } = string.Empty;
    public Guid? ParentId { get; set; }
    public FolderKind Kind { get; set; } = FolderKind.Mixed;
    public Folder? Parent { get; set; }
    public ICollection<Folder> Children { get; set; } = new List<Folder>();
}
