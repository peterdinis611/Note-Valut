using NoteValut.Domain.Enums;

namespace NoteValut.Domain.Entities;

public class NoteBlock
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid NoteId { get; set; }
    public NoteBlockKind Kind { get; set; } = NoteBlockKind.Paragraph;
    public string Text { get; set; } = string.Empty;
    public bool IsChecked { get; set; }
    public int SortOrder { get; set; }
    public Note? Note { get; set; }
}
