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
    int? DurationMs,
    string? Method = null,
    string? Query = null,
    int? EventId = null);

public sealed record AppLogQuery(
    string? UserId,
    string? Level,
    string? Search,
    string? Source = null,
    int Limit = 200,
    int Offset = 0);

public sealed record AppLogSummary(int Total, int Info, int Warning, int Error);
