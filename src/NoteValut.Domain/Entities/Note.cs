using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class Note : Entity
{
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public string SearchText { get; set; } = string.Empty;
    public Guid? FolderId { get; set; }
    public Folder? Folder { get; set; }
    public Guid? ParentId { get; set; }
    public Note? Parent { get; set; }
    public string? ShareToken { get; set; }
    public DateTimeOffset? SharedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public DateTimeOffset? PinnedAt { get; set; }
    public DateTimeOffset? LockedAt { get; set; }
    public DateOnly? DailyOn { get; set; }
    public string? Icon { get; set; }
    public string? Cover { get; set; }
    public ICollection<Note> Children { get; set; } = new List<Note>();
    public ICollection<NoteLink> OutgoingLinks { get; set; } = new List<NoteLink>();
    public ICollection<NoteLink> IncomingLinks { get; set; } = new List<NoteLink>();
    public ICollection<NoteRevision> Revisions { get; set; } = new List<NoteRevision>();
    public ICollection<NoteBlock> Blocks { get; set; } = new List<NoteBlock>();
    public ICollection<NoteTag> NoteTags { get; set; } = new List<NoteTag>();
    public ICollection<NoteFile> Files { get; set; } = new List<NoteFile>();
    public ICollection<NoteComment> Comments { get; set; } = new List<NoteComment>();
}
