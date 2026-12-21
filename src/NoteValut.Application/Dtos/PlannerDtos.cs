using NoteValut.Domain.Enums;

namespace NoteValut.Application.Dtos;

public sealed record SubtaskDto(Guid Id, string Title, bool IsDone, int SortOrder);

public sealed record TagDto(Guid Id, string Name, string Color);

public sealed record FolderDto(Guid Id, string Name, Guid? ParentId, FolderKind Kind);

public sealed record TaskDto(
    Guid Id,
    string Title,
    string? Description,
    DateOnly? DueDate,
    TaskPriority Priority,
    WorkStatus Status,
    Guid? FolderId,
    Guid? NoteId,
    IReadOnlyList<string> Tags,
    IReadOnlyList<SubtaskDto> Subtasks);

public sealed record EventDto(
    Guid Id,
    string Title,
    DateTimeOffset Start,
    DateTimeOffset End,
    string? Description,
    Guid? TaskId,
    Guid? NoteId,
    IReadOnlyList<TagDto> Tags);

public sealed record NoteBlockDto(Guid Id, NoteBlockKind Kind, string Text, bool IsChecked, int SortOrder);

public sealed record NoteDto(
    Guid Id,
    string Title,
    Guid? FolderId,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<NoteBlockDto> Blocks,
    string Content,
    Guid? ParentId = null);

public sealed record NoteFileDto(
    Guid Id,
    Guid NoteId,
    string FileName,
    string ContentType,
    long Size,
    string Kind,
    DateTimeOffset CreatedAt);

public sealed record NoteListItemDto(
    Guid Id,
    string Title,
    Guid? FolderId,
    DateTimeOffset UpdatedAt,
    string? Preview,
    string? FolderName,
    Guid? ParentId = null);

public sealed record HabitTodayDto(
    Guid Id,
    string Title,
    TaskPriority Priority,
    RecurrenceKind Recurrence,
    bool Done);

public sealed record SearchHitDto(string Kind, Guid Id, string Title, string? Detail);

public sealed record SearchCatalogItemDto(string Kind, Guid Id, string Title, string? Detail, string? Body);

public sealed record CreateTaskRequest(
    string Title,
    string? Description,
    DateOnly? DueDate,
    TaskPriority Priority,
    Guid? FolderId,
    IReadOnlyList<string>? Tags);

public sealed record CreateEventRequest(
    string Title,
    DateTimeOffset Start,
    DateTimeOffset End,
    string? Description,
    Guid? TaskId,
    Guid? NoteId,
    IReadOnlyList<string>? Tags = null);

public sealed record UpdateEventRequest(
    string Title,
    DateTimeOffset Start,
    DateTimeOffset End,
    string? Description,
    IReadOnlyList<string>? Tags = null);

public sealed record CreateNoteRequest(string Title, Guid? FolderId, Guid? ParentId = null);

public sealed record DiagramListItemDto(
    Guid Id,
    string Title,
    DateTimeOffset UpdatedAt,
    int Nodes,
    int Edges,
    string Preview);

public sealed record DiagramDto(
    Guid Id,
    string Title,
    string Graph,
    DateTimeOffset UpdatedAt);

public sealed record CreateDiagramRequest(string Title, string? Template = null);

public sealed record SaveDiagramRequest(string Title, string Graph);

public sealed record CustomWidgetDto(
    Guid Id,
    string Name,
    string Source,
    string? Replaces,
    bool Enabled,
    bool Compiled,
    DateTimeOffset UpdatedAt);

public sealed record SaveCustomWidgetRequest(
    string Name,
    string Source,
    string? Replaces,
    bool Enabled,
    bool Compiled);

public sealed record SaveNoteBlockRequest(Guid? Id, NoteBlockKind Kind, string Text, bool IsChecked, int SortOrder);

public sealed record SaveNoteRequest(string Title, Guid? FolderId, IReadOnlyList<SaveNoteBlockRequest> Blocks, string? Content = null);

public sealed record CreateFolderRequest(string Name, Guid? ParentId, FolderKind Kind);

public sealed record CaptureRequest(
    string Kind,
    string Title,
    string? Description,
    DateOnly? DueDate,
    DateTimeOffset? Start,
    DateTimeOffset? End,
    TaskPriority Priority);
