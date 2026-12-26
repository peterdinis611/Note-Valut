namespace NoteValut.Application.Dtos;

public sealed record NoteLookupDto(Guid Id, string Title, string? Icon);

public sealed record NoteBacklinkDto(Guid Id, string Title, string? Icon);

public sealed record NoteRevisionDto(Guid Id, string Title, DateTimeOffset CreatedAt, string Preview);

public sealed record NoteRevisionDetailDto(Guid Id, string Title, string Content, DateTimeOffset CreatedAt);

public sealed record SaveNoteAppearanceRequest(string? Icon, string? Cover);

public sealed record DatabaseListItemDto(Guid Id, string Title, string View, int RowCount, DateTimeOffset UpdatedAt);

public sealed record DatabasePropertyDto(
    Guid Id,
    string Name,
    string Kind,
    IReadOnlyList<string> Options,
    int SortOrder,
    Guid? TargetDatabaseId = null,
    string? RollupRelation = null,
    string? RollupProperty = null,
    string? RollupOp = null,
    string? Formula = null);

public sealed record DatabaseRowDto(
    Guid Id,
    string Title,
    IReadOnlyDictionary<string, string> Values,
    int SortOrder,
    string Content = "<p></p>",
    DateTimeOffset CreatedAt = default,
    DateTimeOffset UpdatedAt = default);

public sealed record DatabaseSavedViewDto(
    Guid Id,
    string Name,
    string View,
    string? Filter,
    string? SortKey,
    bool SortDesc);

public sealed record DatabaseRowTemplateDto(
    Guid Id,
    string Name,
    string Title,
    IReadOnlyDictionary<string, string> Values,
    string Content);

public sealed record DatabaseActionStepDto(string Kind, string Property, string? Value = null, int Days = 0);

public sealed record DatabaseActionDto(Guid Id, string Name, IReadOnlyList<DatabaseActionStepDto> Steps);

public sealed record DatabaseAutomationDto(
    Guid Id,
    string Name,
    string Trigger,
    string Property,
    string? Match,
    IReadOnlyList<DatabaseActionStepDto> Steps);

public sealed record DatabasePersonDto(string Id, string Name);

public sealed record DatabaseRowCommentDto(
    Guid Id,
    Guid? ParentId,
    string AuthorName,
    string Body,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ResolvedAt);

public sealed record DatabaseDto(
    Guid Id,
    string Title,
    string View,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<DatabasePropertyDto> Properties,
    IReadOnlyList<DatabaseRowDto> Rows,
    string? Filter = null,
    string? SortKey = null,
    bool SortDesc = false,
    IReadOnlyList<DatabaseSavedViewDto>? SavedViews = null,
    IReadOnlyList<DatabaseRowTemplateDto>? Templates = null,
    IReadOnlyList<DatabaseActionDto>? Actions = null,
    IReadOnlyList<DatabasePersonDto>? People = null,
    string? FormToken = null,
    bool FormEnabled = false,
    IReadOnlyList<DatabaseAutomationDto>? Automations = null,
    string? ChartGroup = null);

public sealed record CreateDatabaseRequest(string Title);

public sealed record SaveDatabaseRequest(string Title, string View);

public sealed record SaveDatabaseViewRequest(string? Filter, string? SortKey, bool SortDesc);

public sealed record SaveDatabasePropertyRequest(string Name, string Kind, IReadOnlyList<string>? Options = null);

public sealed record SaveDatabaseRowRequest(
    string Title,
    IReadOnlyDictionary<string, string>? Values = null,
    string? Content = null,
    Guid? TemplateId = null);

public sealed record SaveDatabaseSavedViewRequest(string Name, string View, string? Filter, string? SortKey, bool SortDesc);

public sealed record SaveDatabaseRowTemplateRequest(
    string Name,
    string Title,
    IReadOnlyDictionary<string, string>? Values = null,
    string? Content = null);

public sealed record SaveDatabaseActionRequest(string Name, IReadOnlyList<DatabaseActionStepDto>? Steps = null);

public sealed record SaveDatabaseAutomationRequest(
    string Name,
    string Trigger,
    string Property,
    string? Match = null,
    IReadOnlyList<DatabaseActionStepDto>? Steps = null);

public sealed record SaveDatabaseFormRequest(bool Enabled);

public sealed record SaveDatabaseChartRequest(string? Group);

public sealed record PublicFormDto(
    string Title,
    IReadOnlyList<DatabasePropertyDto> Properties);

public sealed record PublicFormSubmitRequest(string Title, IReadOnlyDictionary<string, string>? Values = null);

public sealed record SaveDatabaseRowCommentRequest(string Body, Guid? ParentId = null, Guid? Id = null, bool Resolve = false);

public sealed record ImportCsvRequest(string Csv);

public sealed record CsvImportResultDto(int Added, int Skipped, IReadOnlyList<string> Warnings);

public sealed record DatabaseRowPageDto(
    DatabaseDto Database,
    DatabaseRowDto Row,
    IReadOnlyList<DatabaseRowCommentDto> Comments);

public sealed record ImportSqlRequest(string Script);

public sealed record SqlImportResultDto(
    IReadOnlyList<DatabaseListItemDto> Databases,
    int TableCount,
    int RowCount,
    int RelationCount,
    IReadOnlyList<string> Warnings);

public sealed record DatabaseSchemaColumnDto(
    string Name,
    string Kind,
    Guid? TargetDatabaseId = null,
    string? TargetTitle = null);

public sealed record DatabaseSchemaTableDto(
    Guid Id,
    string Title,
    int RowCount,
    IReadOnlyList<DatabaseSchemaColumnDto> Columns);

public sealed record DatabaseSchemaLinkDto(
    Guid FromId,
    string FromTitle,
    string Property,
    Guid ToId,
    string ToTitle);

public sealed record DatabaseSchemaDto(
    IReadOnlyList<DatabaseSchemaTableDto> Tables,
    IReadOnlyList<DatabaseSchemaLinkDto> Links);
