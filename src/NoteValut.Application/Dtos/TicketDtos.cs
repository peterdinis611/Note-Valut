namespace NoteValut.Application.Dtos;

public sealed record SupportTicketReplyDto(
    Guid Id,
    string AuthorName,
    string Body,
    bool Staff,
    DateTimeOffset CreatedAt);

public sealed record SupportTicketListItemDto(
    Guid Id,
    int Number,
    string Title,
    string Kind,
    string Status,
    string Place,
    string ReporterName,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int ReplyCount,
    bool Mine);

public sealed record SupportTicketDto(
    Guid Id,
    int Number,
    string Title,
    string Body,
    string Kind,
    string Status,
    string Place,
    string ReporterName,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    bool Mine,
    bool CanManage,
    IReadOnlyList<SupportTicketReplyDto> Replies);

public sealed record CreateSupportTicketRequest(
    string Title,
    string Body,
    string Kind,
    string? Place = null);

public sealed record ReplySupportTicketRequest(string Body);

public sealed record SetSupportTicketStatusRequest(string Status);
