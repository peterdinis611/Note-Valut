namespace NoteValut.Logs;

public sealed class AlertingAppLogStore(IAppLogStore inner, IAppAlertSink? alerts) : IAppLogStore
{
    public void Write(AppLogEntry entry)
    {
        inner.Write(entry);
        try
        {
            alerts?.Consider(entry);
        }
        catch
        {
            // Alert delivery must never break request logging.
        }
    }

    public IReadOnlyList<AppLogEntry> Query(AppLogQuery query) => inner.Query(query);

    public int Count(AppLogQuery query) => inner.Count(query);

    public AppLogSummary Summarize(string? userId, string? search, string? source) =>
        inner.Summarize(userId, search, source);

    public int Clear(string? userId) => inner.Clear(userId);
}
