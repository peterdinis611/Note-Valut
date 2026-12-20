namespace NoteValut.Logs;

public interface IAppLogStore
{
    void Write(AppLogEntry entry);
    IReadOnlyList<AppLogEntry> Query(AppLogQuery query);
    AppLogSummary Summarize(string? userId, string? search, string? source);
    int Clear(string? userId);
}
