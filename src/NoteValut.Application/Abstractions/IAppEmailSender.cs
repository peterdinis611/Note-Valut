namespace NoteValut.Application.Abstractions;

public sealed record AppEmailMessage(string To, string Subject, string HtmlBody, string TextBody);

public interface IAppEmailSender
{
    Task SendAsync(AppEmailMessage message, CancellationToken ct = default);
}
