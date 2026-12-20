namespace NoteValut.Logs;

public interface IAppLogStore
{
    void Write(AppLogEntry entry);
    IReadOnlyList<AppLogEntry> Query(AppLogQuery query);
    int Clear(string? userId);
}
