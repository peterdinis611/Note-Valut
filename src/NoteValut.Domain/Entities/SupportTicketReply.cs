using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class SupportTicketReply : Entity
{
    public Guid TicketId { get; set; }
    public string AuthorName { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public bool Staff { get; set; }
}
