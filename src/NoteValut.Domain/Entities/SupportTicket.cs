using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class SupportTicket : Entity
{
    public int Number { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string Kind { get; set; } = "broken";
    public string Status { get; set; } = "open";
    public string Place { get; set; } = string.Empty;
    public List<SupportTicketReply> Replies { get; set; } = [];
}
