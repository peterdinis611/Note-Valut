using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Enums;

namespace NoteValut.Application.Abstractions;

public interface ICurrentUser
{
    string UserId { get; }
    bool IsAuthenticated { get; }
}

public interface IHackerNewsService
{
    Task<PagedResult<HackerNewsStoryDto>> ListAsync(HackerNewsQuery query, CancellationToken ct = default);
}

public interface ILobstersService
{
    Task<PagedResult<LobstersStoryDto>> ListAsync(LobstersQuery query, CancellationToken ct = default);
}

public interface IDevService
{
    Task<PagedResult<DevArticleDto>> ListAsync(DevQuery query, CancellationToken ct = default);
}

public interface IOsvService
{
    Task<OsvLookupDto> QueryAsync(OsvQuery query, CancellationToken ct = default);
}

public interface ILoremIpsumService
{
    Task<LoremPassageDto> GenerateAsync(LoremQuery query, CancellationToken ct = default);
}

public interface IPicsumService
{
    Task<PagedResult<PicsumPhotoDto>> ListAsync(PicsumQuery query, CancellationToken ct = default);
}

public interface IBbcWorldService
{
    Task<PagedResult<BbcStoryDto>> ListAsync(BbcQuery query, CancellationToken ct = default);
}

public interface IWeatherService
{
    Task<IReadOnlyList<WeatherPlaceDto>> SearchAsync(WeatherSearchQuery query, CancellationToken ct = default);
    Task<WeatherForecastDto> GetAsync(WeatherQuery query, CancellationToken ct = default);
}

public interface ITaskService
{
    Task<PagedResult<TaskDto>> ListAsync(string userId, TaskQuery query, CancellationToken ct = default);
    Task<TaskDto?> GetAsync(string userId, Guid id, CancellationToken ct = default);
    Task<TaskDto> CreateAsync(string userId, CreateTaskRequest request, CancellationToken ct = default);
    Task<TaskDto?> UpdateAsync(string userId, Guid id, UpdateTaskRequest request, CancellationToken ct = default);
    Task<TaskDto?> SetStatusAsync(string userId, Guid id, WorkStatus status, CancellationToken ct = default);
    Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default);
    Task<TaskFileDto> AddFileAsync(string userId, Guid taskId, string fileName, string? contentType, Stream content, long size, CancellationToken ct = default);
    Task<(TaskFileDto File, Stream Content)?> OpenFileAsync(string userId, Guid fileId, CancellationToken ct = default);
    Task<bool> DeleteFileAsync(string userId, Guid fileId, CancellationToken ct = default);
}

public interface IEventService
{
    Task<IReadOnlyList<EventDto>> ListRangeAsync(string userId, EventRangeQuery query, CancellationToken ct = default);
    Task<EventDto?> GetAsync(string userId, Guid id, CancellationToken ct = default);
    Task<EventDto> CreateAsync(string userId, CreateEventRequest request, CancellationToken ct = default);
    Task<EventDto?> UpdateAsync(string userId, Guid id, UpdateEventRequest request, CancellationToken ct = default);
    Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default);
}

public interface INoteService
{
    Task<IReadOnlyList<NoteListItemDto>> ListAsync(string userId, NoteQuery query, CancellationToken ct = default);
    Task<PagedResult<NoteListItemDto>> ListPagedAsync(string userId, NoteQuery query, CancellationToken ct = default);
    Task<NoteDto?> GetAsync(string userId, Guid id, CancellationToken ct = default);
    Task<NoteDto> CreateAsync(string userId, CreateNoteRequest request, CancellationToken ct = default);
    Task<NoteDto?> SaveAsync(string userId, Guid id, SaveNoteRequest request, CancellationToken ct = default);
    Task<NoteDto?> MoveAsync(string userId, Guid id, Guid? parentId, CancellationToken ct = default);
    Task<NoteDto?> SetPinnedAsync(string userId, Guid id, bool pinned, CancellationToken ct = default);
    Task<IReadOnlyList<NoteListItemDto>> ListPinnedAsync(string userId, CancellationToken ct = default);
    Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default);
    Task<int> DeleteAllAsync(string userId, NoteQuery query, CancellationToken ct = default);
    Task<IReadOnlyList<NoteLookupDto>> LookupAsync(string userId, string? query, CancellationToken ct = default);
    Task<IReadOnlyList<NoteBacklinkDto>> BacklinksAsync(string userId, Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<NoteRevisionDto>> ListRevisionsAsync(string userId, Guid id, CancellationToken ct = default);
    Task<NoteRevisionDetailDto?> GetRevisionAsync(string userId, Guid id, Guid revisionId, CancellationToken ct = default);
    Task<NoteDto?> RestoreRevisionAsync(string userId, Guid id, Guid revisionId, CancellationToken ct = default);
    Task<NoteDto?> SetAppearanceAsync(string userId, Guid id, SaveNoteAppearanceRequest request, CancellationToken ct = default);
    Task<NoteDto?> SetLockedAsync(string userId, Guid id, bool locked, CancellationToken ct = default);
    Task<IReadOnlyList<NoteDto>> ImportMarkdownAsync(string userId, IReadOnlyList<(string FileName, string Markdown)> files, CancellationToken ct = default);
    Task<IReadOnlyList<NoteCommentDto>> ListCommentsAsync(string userId, Guid noteId, CancellationToken ct = default);
    Task<NoteCommentDto> SaveCommentAsync(string userId, Guid noteId, SaveNoteCommentRequest request, CancellationToken ct = default);
    Task<NoteCommentDto> SaveCommentAsync(string userId, Guid noteId, SaveNoteCommentRequest request, string actorId, CancellationToken ct = default);
    Task<bool> DeleteCommentAsync(string userId, Guid noteId, Guid commentId, CancellationToken ct = default);
    Task<bool> DeleteCommentAsync(string userId, Guid noteId, Guid commentId, string actorId, CancellationToken ct = default);
    Task<SyncedBlockDto> CreateSyncedBlockAsync(string userId, string? content, CancellationToken ct = default);
    Task<SyncedBlockDto?> GetSyncedBlockAsync(string userId, Guid id, CancellationToken ct = default);
    Task<NoteGraphDto> GraphAsync(string userId, Guid? aroundId = null, int depth = 2, CancellationToken ct = default);
    Task<NoteGraphDto?> AddGraphLinkAsync(string userId, Guid sourceId, Guid targetId, Guid? aroundId = null, int depth = 2, CancellationToken ct = default);
    Task<NoteGraphDto?> RemoveGraphLinkAsync(string userId, Guid sourceId, Guid targetId, Guid? aroundId = null, int depth = 2, CancellationToken ct = default);
    Task<IReadOnlyList<NoteBacklinkDto>> OutgoingAsync(string userId, Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<NoteMentionDto>> UnlinkedMentionsAsync(string userId, Guid id, CancellationToken ct = default);
    Task<NotePreviewDto?> PreviewAsync(string userId, Guid id, CancellationToken ct = default);
    Task<NoteDto> OpenDailyAsync(string userId, DateOnly date, string? language = null, CancellationToken ct = default);
    Task<IReadOnlyList<NoteMarkdownFileDto>> ExportMarkdownAsync(string userId, Guid? id = null, CancellationToken ct = default);
}

public interface IDatabaseService
{
    Task<IReadOnlyList<DatabaseListItemDto>> ListAsync(string userId, CancellationToken ct = default);
    Task<DatabaseDto?> GetAsync(string userId, Guid id, CancellationToken ct = default);
    Task<DatabaseDto?> GetAsync(string userId, Guid id, string viewerId, CancellationToken ct = default);
    Task<DatabaseDto> CreateAsync(string userId, CreateDatabaseRequest request, CancellationToken ct = default);
    Task<DatabaseDto?> SaveAsync(string userId, Guid id, SaveDatabaseRequest request, CancellationToken ct = default);
    Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default);
    Task<DatabaseDto?> AddPropertyAsync(string userId, Guid id, SaveDatabasePropertyRequest request, CancellationToken ct = default);
    Task<DatabaseDto?> RemovePropertyAsync(string userId, Guid id, Guid propertyId, CancellationToken ct = default);
    Task<DatabaseDto?> AddRowAsync(string userId, Guid id, SaveDatabaseRowRequest request, CancellationToken ct = default);
    Task<DatabaseDto?> SaveRowAsync(string userId, Guid id, Guid rowId, SaveDatabaseRowRequest request, CancellationToken ct = default);
    Task<DatabaseDto?> DeleteRowAsync(string userId, Guid id, Guid rowId, CancellationToken ct = default);
    Task<DatabaseDto?> SaveViewAsync(string userId, Guid id, SaveDatabaseViewRequest request, CancellationToken ct = default);
    Task<SqlImportResultDto> ImportSqlAsync(string userId, string script, CancellationToken ct = default);
    Task<DatabaseSchemaDto> SchemaAsync(string userId, CancellationToken ct = default);
    Task<DatabaseRowPageDto?> GetRowPageAsync(string userId, Guid id, Guid rowId, CancellationToken ct = default);
    Task<DatabaseDto?> SaveSavedViewAsync(string userId, Guid id, string viewerId, SaveDatabaseSavedViewRequest request, CancellationToken ct = default);
    Task<DatabaseDto?> DeleteSavedViewAsync(string userId, Guid id, string viewerId, Guid viewId, CancellationToken ct = default);
    Task<DatabaseDto?> SaveTemplateAsync(string userId, Guid id, SaveDatabaseRowTemplateRequest request, CancellationToken ct = default);
    Task<DatabaseDto?> DeleteTemplateAsync(string userId, Guid id, Guid templateId, CancellationToken ct = default);
    Task<string> ExportCsvAsync(string userId, Guid id, CancellationToken ct = default);
    Task<CsvImportResultDto> ImportCsvAsync(string userId, Guid id, string csv, CancellationToken ct = default);
    Task<DatabaseDto?> SaveActionAsync(string userId, Guid id, SaveDatabaseActionRequest request, CancellationToken ct = default);
    Task<DatabaseDto?> DeleteActionAsync(string userId, Guid id, Guid actionId, CancellationToken ct = default);
    Task<DatabaseDto?> RunActionAsync(string userId, Guid id, Guid rowId, Guid actionId, CancellationToken ct = default);
    Task<DatabaseDto?> SaveAutomationAsync(string userId, Guid id, SaveDatabaseAutomationRequest request, CancellationToken ct = default);
    Task<DatabaseDto?> DeleteAutomationAsync(string userId, Guid id, Guid automationId, CancellationToken ct = default);
    Task<DatabaseDto?> SaveFormAsync(string userId, Guid id, SaveDatabaseFormRequest request, CancellationToken ct = default);
    Task<DatabaseDto?> SaveChartAsync(string userId, Guid id, SaveDatabaseChartRequest request, CancellationToken ct = default);
    Task<PublicFormDto?> ReadFormAsync(string token, CancellationToken ct = default);
    Task SubmitFormAsync(string token, PublicFormSubmitRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<DatabaseRowCommentDto>> ListRowCommentsAsync(string userId, Guid id, Guid rowId, CancellationToken ct = default);
    Task<DatabaseRowCommentDto> SaveRowCommentAsync(string userId, Guid id, Guid rowId, string actorId, SaveDatabaseRowCommentRequest request, CancellationToken ct = default);
    Task<bool> DeleteRowCommentAsync(string userId, Guid id, Guid rowId, Guid commentId, string actorId, CancellationToken ct = default);
    Task<IReadOnlyList<DatabasePersonDto>> PeopleAsync(string userId, CancellationToken ct = default);
}

public interface IInboxService
{
    Task<IReadOnlyList<InboxItemDto>> ListAsync(string userId, CancellationToken ct = default);
    Task<int> UnreadCountAsync(string userId, CancellationToken ct = default);
    Task MarkReadAsync(string userId, Guid id, CancellationToken ct = default);
    Task MarkAllReadAsync(string userId, CancellationToken ct = default);
    Task NotifyMentionsAsync(string actorId, string ownerId, string kind, Guid itemId, string title, string href, string text, CancellationToken ct = default);
    Task NotifyCommentAsync(string actorId, string ownerId, string title, string href, string body, CancellationToken ct = default);
    Task NotifyTicketAsync(string userId, string title, string body, string href, CancellationToken ct = default);
}

public interface ISupportTicketService
{
    Task<IReadOnlyList<SupportTicketListItemDto>> ListMineAsync(string userId, CancellationToken ct = default);
    Task<IReadOnlyList<SupportTicketListItemDto>> ListQueueAsync(string actorId, CancellationToken ct = default);
    Task<IReadOnlyList<SupportTicketListItemDto>> ListDeskQueueAsync(CancellationToken ct = default);
    Task<SupportTicketDto?> GetAsync(string userId, Guid id, CancellationToken ct = default);
    Task<SupportTicketDto?> GetDeskAsync(Guid id, CancellationToken ct = default);
    Task<SupportTicketDto> CreateAsync(string userId, CreateSupportTicketRequest request, CancellationToken ct = default);
    Task<SupportTicketDto?> ReplyAsync(string userId, Guid id, ReplySupportTicketRequest request, CancellationToken ct = default);
    Task<SupportTicketDto?> ReplyDeskAsync(string operatorId, string operatorName, Guid id, ReplySupportTicketRequest request, CancellationToken ct = default);
    Task<SupportTicketDto?> SetStatusAsync(string userId, Guid id, SetSupportTicketStatusRequest request, CancellationToken ct = default);
    Task<SupportTicketDto?> SetDeskStatusAsync(Guid id, SetSupportTicketStatusRequest request, CancellationToken ct = default);
    Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default);
    Task<bool> DeleteDeskAsync(Guid id, CancellationToken ct = default);
    Task<int> OpenCountAsync(CancellationToken ct = default);
}

public interface IPresenceService
{
    IReadOnlyList<PresenceSeatDto> List(string kind, Guid id);
    void Beat(string kind, Guid id, string userId, string name, bool editing);
}

public interface IVaultFileService
{
    Task<VaultFileDto> AddAsync(string userId, string fileName, string? contentType, Stream content, long size, CancellationToken ct = default);
    Task<VaultFileOpen?> OpenAsync(string userId, Guid id, CancellationToken ct = default);
}

public interface ILinkPreviewService
{
    Task<LinkPreviewDto> ReadAsync(string url, CancellationToken ct = default);
}

public interface ITrashService
{
    Task<IReadOnlyList<TrashItemDto>> ListAsync(string userId, CancellationToken ct = default);
    Task<bool> RestoreAsync(string userId, string kind, Guid id, CancellationToken ct = default);
    Task<bool> PurgeAsync(string userId, string kind, Guid id, CancellationToken ct = default);
    Task<int> EmptyAsync(string userId, CancellationToken ct = default);
}

public interface IReminderService
{
    Task<IReadOnlyList<ReminderNoticeDto>> ListAsync(string userId, CancellationToken ct = default);
    Task<IReadOnlyList<UpcomingReminderDto>> UpcomingAsync(string userId, CancellationToken ct = default);
    Task<int> UnreadCountAsync(string userId, CancellationToken ct = default);
    Task MarkReadAsync(string userId, Guid id, CancellationToken ct = default);
    Task MarkAllReadAsync(string userId, CancellationToken ct = default);
    Task DismissAsync(string userId, Guid id, CancellationToken ct = default);
    Task DismissReadAsync(string userId, CancellationToken ct = default);
    Task SnoozeAsync(string userId, Guid id, int minutes, CancellationToken ct = default);
    Task<int> DispatchDueAsync(CancellationToken ct = default);
    Task<int> DispatchDueAsync(string userId, CancellationToken ct = default);
}

public interface INoteTemplateService
{
    Task<IReadOnlyList<TemplateListItemDto>> ListAsync(string userId, TemplateQuery query, CancellationToken ct = default);
    Task<PagedResult<TemplateListItemDto>> ListPagedAsync(string userId, TemplateQuery query, CancellationToken ct = default);
    Task<TemplateDto?> GetAsync(string userId, Guid id, string? language = null, CancellationToken ct = default);
    Task<TemplateDto> CreateAsync(string userId, CreateTemplateRequest request, CancellationToken ct = default);
    Task<TemplateDto?> SaveAsync(string userId, Guid id, SaveTemplateRequest request, CancellationToken ct = default);
    Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default);
    Task<NoteDto> ApplyAsync(string userId, Guid id, string? language = null, CancellationToken ct = default);
}

public interface IDiagramService
{
    Task<IReadOnlyList<DiagramListItemDto>> ListAsync(string userId, DiagramQuery query, CancellationToken ct = default);
    Task<PagedResult<DiagramListItemDto>> ListPagedAsync(string userId, DiagramQuery query, CancellationToken ct = default);
    Task<DiagramDto?> GetAsync(string userId, Guid id, CancellationToken ct = default);
    Task<DiagramDto> CreateAsync(string userId, CreateDiagramRequest request, CancellationToken ct = default);
    Task<DiagramDto?> SaveAsync(string userId, Guid id, SaveDiagramRequest request, CancellationToken ct = default);
    Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default);
}

public interface INoteFileService
{
    Task<IReadOnlyList<NoteFileDto>> ListAsync(string userId, Guid noteId, CancellationToken ct = default);
    Task<NoteFileDto> AddAsync(string userId, Guid noteId, string fileName, string? contentType, Stream content, long size, CancellationToken ct = default);
    Task<NoteFileOpen?> OpenAsync(string userId, Guid fileId, CancellationToken ct = default);
    Task<bool> DeleteAsync(string userId, Guid fileId, CancellationToken ct = default);
    Task DeleteForNoteAsync(string userId, Guid noteId, CancellationToken ct = default);
    Task<NoteFileOpen?> OpenSharedAsync(string token, Guid fileId, CancellationToken ct = default);
}

public interface INoteShareService
{
    Task<NoteShareDto?> GetAsync(string userId, Guid noteId, CancellationToken ct = default);
    Task<NoteShareDto?> PublishAsync(string userId, Guid noteId, bool rotate = false, CancellationToken ct = default);
    Task<bool> RevokeAsync(string userId, Guid noteId, CancellationToken ct = default);
    Task<SharedNoteDto?> ReadAsync(string token, CancellationToken ct = default);
    Task SendPdfAsync(string userId, Guid noteId, string email, string senderName, string language, byte[] pdf, CancellationToken ct = default);
}

public sealed class NoteFileOpen : IAsyncDisposable
{
    public required NoteFileDto File { get; init; }
    public required Stream Content { get; init; }

    public ValueTask DisposeAsync() => Content.DisposeAsync();
}

public sealed class VaultFileOpen : IAsyncDisposable
{
    public required VaultFileDto File { get; init; }
    public required Stream Content { get; init; }

    public ValueTask DisposeAsync() => Content.DisposeAsync();
}

public interface ICustomWidgetService
{
    Task<IReadOnlyList<CustomWidgetDto>> ListAsync(string userId, CancellationToken ct = default);
    Task<CustomWidgetDto?> GetAsync(string userId, Guid id, CancellationToken ct = default);
    Task<CustomWidgetDto> CreateAsync(string userId, CancellationToken ct = default);
    Task<CustomWidgetDto?> SaveAsync(string userId, Guid id, SaveCustomWidgetRequest request, CancellationToken ct = default);
    Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default);
}

public interface IFolderService
{
    Task<IReadOnlyList<FolderDto>> ListAsync(string userId, CancellationToken ct = default);
    Task<FolderDto> CreateAsync(string userId, CreateFolderRequest request, CancellationToken ct = default);
    Task<FolderDto?> MoveAsync(string userId, Guid id, Guid? parentId, CancellationToken ct = default);
}

public interface ITagService
{
    Task<IReadOnlyList<TagDto>> ListAsync(string userId, CancellationToken ct = default);
    Task<TagDto> CreateAsync(string userId, CreateTagRequest request, CancellationToken ct = default);
}

public interface ITripService
{
    Task<IReadOnlyList<TripListItemDto>> ListAsync(string userId, CancellationToken ct = default);
    Task<TripDto?> GetAsync(string userId, Guid id, CancellationToken ct = default);
    Task<TripDto> CreateAsync(string userId, CreateTripRequest request, CancellationToken ct = default);
    Task<TripDto?> UpdateAsync(string userId, Guid id, UpdateTripRequest request, CancellationToken ct = default);
    Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default);
    Task<TripDto?> AddStopAsync(string userId, Guid tripId, SaveTripStopRequest request, CancellationToken ct = default);
    Task<TripDto?> UpdateStopAsync(string userId, Guid tripId, Guid stopId, SaveTripStopRequest request, CancellationToken ct = default);
    Task<TripDto?> DeleteStopAsync(string userId, Guid tripId, Guid stopId, CancellationToken ct = default);
    Task<TripDto?> AddPackItemAsync(string userId, Guid tripId, SaveTripPackRequest request, CancellationToken ct = default);
    Task<TripDto?> UpdatePackItemAsync(string userId, Guid tripId, Guid itemId, SaveTripPackRequest request, CancellationToken ct = default);
    Task<TripDto?> DeletePackItemAsync(string userId, Guid tripId, Guid itemId, CancellationToken ct = default);
}

public interface IHabitService
{
    Task<IReadOnlyList<HabitTodayDto>> ListForDateAsync(string userId, DateOnly date, CancellationToken ct = default);
    Task<HabitTodayDto?> ToggleAsync(string userId, Guid habitId, DateOnly date, CancellationToken ct = default);
}

public interface ISearchService
{
    Task<IReadOnlyList<SearchHitDto>> SearchAsync(string userId, SearchQuery query, CancellationToken ct = default);
    Task<IReadOnlyList<SearchCatalogItemDto>> CatalogAsync(string userId, string? language = null, CancellationToken ct = default);
}

public interface ICaptureService
{
    Task<SearchHitDto> CaptureAsync(string userId, CaptureRequest request, CancellationToken ct = default);
}

public interface IVaultService
{
    Task<VaultSummaryDto> GetSummaryAsync(string userId, CancellationToken ct = default);
}

public interface IGoogleCalendarService
{
    Task<GoogleCalendarStatusDto> GetStatusAsync(string userId, string redirectUri, CancellationToken ct = default);
    Task<GoogleCalendarStatusDto> SaveCredentialsAsync(string userId, string redirectUri, SaveGoogleCalendarRequest request, CancellationToken ct = default);
    Task<string> CreateAuthorizationUrlAsync(string userId, string redirectUri, CancellationToken ct = default);
    Task CompleteAuthorizationAsync(string userId, string code, string state, string redirectUri, CancellationToken ct = default);
    Task<GoogleCalendarStatusDto> SaveCalendarsAsync(string userId, string redirectUri, SaveGoogleCalendarsRequest request, CancellationToken ct = default);
    Task<GoogleCalendarStatusDto> SyncAsync(string userId, string redirectUri, CancellationToken ct = default);
    Task DisconnectAsync(string userId, CancellationToken ct = default);
    Task<IReadOnlyList<EventDto>> ListEventsAsync(string userId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);
}

public interface IJiraService
{
    Task<JiraStatusDto> GetStatusAsync(string userId, CancellationToken ct = default);
    Task<JiraStatusDto> ConnectAsync(string userId, ConnectJiraRequest request, CancellationToken ct = default);
    Task DisconnectAsync(string userId, CancellationToken ct = default);
    Task<IReadOnlyList<JiraIssueDto>> ListIssuesAsync(string userId, CancellationToken ct = default);
    Task<JiraStatusDto> SyncAsync(string userId, CancellationToken ct = default);
    Task<TaskDto> ImportAsync(string userId, string issueKey, CancellationToken ct = default);
}

public interface IClockifyService
{
    Task<ClockifyStatusDto> GetStatusAsync(string userId, CancellationToken ct = default);
    Task<IReadOnlyList<ClockifyLogDto>> ListLogsAsync(string userId, Guid taskId, CancellationToken ct = default);
    Task<ClockifyStatusDto> StartAsync(string userId, Guid taskId, CancellationToken ct = default);
    Task<ClockifyStatusDto> StopAsync(string userId, CancellationToken ct = default);
    Task<ClockifyStatusDto> LogAsync(string userId, Guid taskId, int minutes, CancellationToken ct = default);
}

public interface IAiService
{
    Task<AiStatusDto> GetStatusAsync(string userId, CancellationToken ct = default);
    Task<AiStatusDto> SaveAsync(string userId, SaveAiRequest request, CancellationToken ct = default);
    Task DisconnectAsync(string userId, CancellationToken ct = default);
    Task<AiAskDto> AskAsync(string userId, AiAskRequest request, CancellationToken ct = default);
}
