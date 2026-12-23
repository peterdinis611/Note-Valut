namespace NoteValut.Web;

public sealed class VaultPulse
{
    public event Func<Task>? Changed;

    public Task NotifyAsync() => Changed?.Invoke() ?? Task.CompletedTask;
}
