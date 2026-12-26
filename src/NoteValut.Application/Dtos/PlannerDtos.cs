using NoteValut.Domain.Enums;

namespace NoteValut.Application.Dtos;

public sealed record SubtaskDto(Guid Id, string Title, bool IsDone, int SortOrder);

public sealed record TaskFileDto(Guid Id, string FileName, string ContentType, long Size);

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
    IReadOnlyList<SubtaskDto> Subtasks,
    DateTimeOffset? ReminderAt = null,
    RecurrenceKind? Recurrence = null,
    IReadOnlyList<TaskFileDto>? Files = null);

public sealed record EventDto(
    Guid Id,
    string Title,
    DateTimeOffset Start,
    DateTimeOffset End,
    string? Description,
    Guid? TaskId,
    Guid? NoteId,
    IReadOnlyList<TagDto> Tags,
    string Source = "vault",
    string? ExternalUrl = null,
    bool AllDay = false,
    int? ReminderMinutesBefore = null);

public sealed record GoogleCalendarChoiceDto(string Id, string Name, bool Selected, bool Primary);

public sealed record GoogleCalendarStatusDto(
    bool HasCredentials,
    bool Connected,
    string? ClientId,
    string? AccountEmail,
    string RedirectUri,
    DateTimeOffset? ConnectedAt,
    DateTimeOffset? LastSyncAt,
    string? LastError,
    IReadOnlyList<GoogleCalendarChoiceDto> Calendars);

public sealed class SaveGoogleCalendarRequest
{
    public string ClientId { get; set; } = string.Empty;
    public string? ClientSecret { get; set; }
}

public sealed class SaveGoogleCalendarsRequest
{
    public List<string> CalendarIds { get; set; } = [];
}

public sealed record JiraIssueDto(
    string Id,
    string Key,
    string Title,
    string Status,
    string StatusCategory,
    string? Priority,
    DateOnly? DueDate,
    string Project,
    string Type,
    string Url,
    string? Description);

public sealed record JiraStatusDto(
    bool Connected,
    string? SiteUrl,
    string? Email,
    string? DisplayName,
    string? ProjectKey,
    DateTimeOffset? ConnectedAt,
    DateTimeOffset? LastSyncAt,
    string? LastError);

public sealed class ConnectJiraRequest
{
    public string SiteUrl { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? ApiToken { get; set; }
    public string? ProjectKey { get; set; }
}

public sealed record ClockifyChoiceDto(string Id, string Name);

public sealed record ClockifyTaskTimeDto(Guid TaskId, int Minutes, bool Running, DateTimeOffset? StartedAt);

public sealed record ClockifyLogDto(
    Guid Id,
    Guid TaskId,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    int Minutes);

public sealed record ClockifyStatusDto(
    bool Connected,
    string? DisplayName,
    string? Email,
    string? WorkspaceId,
    string? WorkspaceName,
    string? ProjectId,
    string? ProjectName,
    DateTimeOffset? ConnectedAt,
    string? LastError,
    Guid? RunningTaskId,
    string? RunningTaskTitle,
    DateTimeOffset? RunningStartedAt,
    IReadOnlyList<ClockifyTaskTimeDto> TaskTimes);

public sealed class ConnectClockifyRequest
{
    public string? ApiKey { get; set; }
    public string? WorkspaceId { get; set; }
    public string? ProjectId { get; set; }
}

public sealed class SaveClockifyTargetRequest
{
    public string? WorkspaceId { get; set; }
    public string? ProjectId { get; set; }
}

public sealed class LogClockifyRequest
{
    public int Minutes { get; set; }
}

public sealed record AiStatusDto(
    bool Connected,
    string BaseUrl,
    string Model,
    DateTimeOffset? ConnectedAt,
    string? LastError);

public sealed class SaveAiRequest
{
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    public string Model { get; set; } = "gpt-4o-mini";
    public string? ApiKey { get; set; }
}

public sealed class AiAskRequest
{
    public string Action { get; set; } = "chat";
    public string Prompt { get; set; } = string.Empty;
    public string? Context { get; set; }
    public string? Language { get; set; }
}

public sealed record AiAskDto(string Text, string Html);

public sealed record NoteBlockDto(Guid Id, NoteBlockKind Kind, string Text, bool IsChecked, int SortOrder);

public sealed record NoteDto(
    Guid Id,
    string Title,
    Guid? FolderId,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<NoteBlockDto> Blocks,
    string Content,
    Guid? ParentId = null,
    bool Pinned = false,
    string? Icon = null,
    string? Cover = null,
    bool Locked = false,
    DateOnly? DailyOn = null);

public sealed record NoteGraphNodeDto(Guid Id, string Title, string? Icon, int Degree);

public sealed record NoteGraphEdgeDto(Guid SourceId, Guid TargetId);

public sealed record NoteGraphDto(
    IReadOnlyList<NoteGraphNodeDto> Nodes,
    IReadOnlyList<NoteGraphEdgeDto> Edges,
    Guid? FocusId = null);

public sealed record GraphLinkRequest(Guid SourceId, Guid TargetId);

public sealed record NoteMentionDto(Guid Id, string Title, string? Icon, string Snippet);

public sealed record NotePreviewDto(Guid Id, string Title, string? Icon, string? Preview);

public sealed record NoteMarkdownFileDto(string FileName, string Markdown);

public sealed record NoteCommentDto(
    Guid Id,
    string BlockId,
    string Body,
    DateTimeOffset UpdatedAt,
    Guid? ParentId = null,
    string AuthorName = "",
    DateTimeOffset? ResolvedAt = null);

public sealed record SaveNoteCommentRequest(
    string BlockId,
    string Body,
    Guid? Id = null,
    Guid? ParentId = null,
    bool Resolve = false);

public sealed record InboxItemDto(
    Guid Id,
    string Kind,
    string Title,
    string Body,
    string Href,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);

public sealed record PresenceSeatDto(string UserId, string Name, bool Editing, DateTimeOffset SeenAt);

public sealed record PresenceBeatRequest(string Kind, Guid Id, bool Editing = false);

public sealed record LinkPreviewDto(string Url, string Title, string? Description);

public sealed record SyncedBlockDto(Guid Id, string Content, DateTimeOffset UpdatedAt);

public sealed record VaultFileDto(Guid Id, string FileName, string ContentType, long Size, DateTimeOffset CreatedAt);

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
    Guid? ParentId = null,
    string? ParentTitle = null,
    bool Pinned = false,
    string? Icon = null,
    string? Cover = null);

public sealed record HabitTodayDto(
    Guid Id,
    string Title,
    TaskPriority Priority,
    RecurrenceKind Recurrence,
    bool Done);

public sealed record TrashItemDto(string Kind, Guid Id, string Title, DateTimeOffset DeletedAt, string? Detail);

public sealed record ReminderNoticeDto(Guid Id, string Kind, Guid TargetId, string Title, DateTimeOffset DueAt, DateTimeOffset CreatedAt, bool Read);

public sealed record UpcomingReminderDto(string Kind, Guid TargetId, string Title, DateTimeOffset DueAt);

public sealed record SnoozeReminderRequest(int Minutes);

public sealed record SearchHitDto(string Kind, Guid Id, string Title, string? Detail);

public sealed record SearchCatalogItemDto(string Kind, Guid Id, string Title, string? Detail, string? Body);

public sealed record CreateTaskRequest(
    string Title,
    string? Description,
    DateOnly? DueDate,
    TaskPriority Priority,
    Guid? FolderId,
    IReadOnlyList<string>? Tags,
    DateTimeOffset? ReminderAt = null,
    RecurrenceKind? Recurrence = null);

public sealed record UpdateTaskRequest(
    string Title,
    string? Description,
    DateOnly? DueDate,
    TaskPriority Priority,
    DateTimeOffset? ReminderAt,
    RecurrenceKind? Recurrence = null);

public sealed record CreateEventRequest(
    string Title,
    DateTimeOffset Start,
    DateTimeOffset End,
    string? Description,
    Guid? TaskId,
    Guid? NoteId,
    IReadOnlyList<string>? Tags = null,
    int? ReminderMinutesBefore = null);

public sealed record UpdateEventRequest(
    string Title,
    DateTimeOffset Start,
    DateTimeOffset End,
    string? Description,
    IReadOnlyList<string>? Tags = null,
    int? ReminderMinutesBefore = null);

public sealed record CreateNoteRequest(string Title, Guid? FolderId, Guid? ParentId = null, string? Content = null);

public sealed record TemplateListItemDto(
    Guid Id,
    string Title,
    string? Summary,
    string Category,
    string? Preview,
    bool BuiltIn,
    string? Key,
    DateTimeOffset UpdatedAt);

public sealed record TemplateDto(
    Guid Id,
    string Title,
    string? Summary,
    string Category,
    string Content,
    DateTimeOffset UpdatedAt,
    bool BuiltIn,
    string? Key);

public sealed record CreateTemplateRequest(
    string Title,
    string? Summary = null,
    string? Category = null,
    string? Content = null,
    string? FromPreset = null,
    string? Language = null);

public sealed record SaveTemplateRequest(
    string Title,
    string? Summary,
    string? Category,
    string Content);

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

public sealed record NoteShareDto(string Token, DateTimeOffset SharedAt);

public sealed record SharedFileDto(Guid Id, string FileName, string Kind, long Size);

public sealed record SharedNoteDto(
    string Title,
    string Html,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<SharedFileDto> Files,
    string? Icon = null,
    string? Cover = null);

public sealed record CreateFolderRequest(string Name, Guid? ParentId, FolderKind Kind);

public sealed record CreateTagRequest(string Name, string? Color = null);

public sealed record CaptureRequest(
    string Kind,
    string Title,
    string? Description,
    DateOnly? DueDate,
    DateTimeOffset? Start,
    DateTimeOffset? End,
    TaskPriority Priority);
