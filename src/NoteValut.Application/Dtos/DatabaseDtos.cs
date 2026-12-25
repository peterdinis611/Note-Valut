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
    string? RollupOp = null);

public sealed record DatabaseRowDto(Guid Id, string Title, IReadOnlyDictionary<string, string> Values, int SortOrder);

public sealed record DatabaseDto(
    Guid Id,
    string Title,
    string View,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<DatabasePropertyDto> Properties,
    IReadOnlyList<DatabaseRowDto> Rows,
    string? Filter = null,
    string? SortKey = null,
    bool SortDesc = false);

public sealed record CreateDatabaseRequest(string Title);

public sealed record SaveDatabaseRequest(string Title, string View);

public sealed record SaveDatabaseViewRequest(string? Filter, string? SortKey, bool SortDesc);

public sealed record SaveDatabasePropertyRequest(string Name, string Kind, IReadOnlyList<string>? Options = null);

public sealed record SaveDatabaseRowRequest(string Title, IReadOnlyDictionary<string, string>? Values = null);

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
