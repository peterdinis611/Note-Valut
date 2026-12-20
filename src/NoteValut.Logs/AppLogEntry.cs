namespace NoteValut.Logs;

public sealed record AppLogEntry(
    long Id,
    DateTimeOffset At,
    string Level,
    string Category,
    string Message,
    string? Exception,
    string? UserId,
    string? Path,
    int? Status,
    int? DurationMs);

public sealed record AppLogQuery(
    string? UserId,
    string? Level,
    string? Search,
    int Limit = 200);
