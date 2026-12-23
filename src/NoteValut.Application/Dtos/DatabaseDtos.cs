namespace NoteValut.Application.Dtos;

public sealed record NoteLookupDto(Guid Id, string Title, string? Icon);

public sealed record NoteBacklinkDto(Guid Id, string Title, string? Icon);

public sealed record NoteRevisionDto(Guid Id, string Title, DateTimeOffset CreatedAt, string Preview);

public sealed record NoteRevisionDetailDto(Guid Id, string Title, string Content, DateTimeOffset CreatedAt);

public sealed record SaveNoteAppearanceRequest(string? Icon, string? Cover);

public sealed record DatabaseListItemDto(Guid Id, string Title, string View, int RowCount, DateTimeOffset UpdatedAt);

public sealed record DatabasePropertyDto(Guid Id, string Name, string Kind, IReadOnlyList<string> Options, int SortOrder);

public sealed record DatabaseRowDto(Guid Id, string Title, IReadOnlyDictionary<string, string> Values, int SortOrder);

public sealed record DatabaseDto(
    Guid Id,
    string Title,
    string View,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<DatabasePropertyDto> Properties,
    IReadOnlyList<DatabaseRowDto> Rows);

public sealed record CreateDatabaseRequest(string Title);

public sealed record SaveDatabaseRequest(string Title, string View);

public sealed record SaveDatabasePropertyRequest(string Name, string Kind, IReadOnlyList<string>? Options = null);

public sealed record SaveDatabaseRowRequest(string Title, IReadOnlyDictionary<string, string>? Values = null);
