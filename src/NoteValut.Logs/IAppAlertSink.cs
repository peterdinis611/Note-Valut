namespace NoteValut.Logs;

public interface IAppAlertSink
{
    void Consider(AppLogEntry entry);
}
