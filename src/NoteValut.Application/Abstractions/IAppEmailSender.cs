namespace NoteValut.Application.Abstractions;

public sealed record AppEmailAttachment(string FileName, string ContentType, byte[] Content);

public sealed record AppEmailMessage(
    string To,
    string Subject,
    string HtmlBody,
    string TextBody,
    IReadOnlyList<AppEmailAttachment>? Attachments = null);

public interface IAppEmailSender
{
    Task SendAsync(AppEmailMessage message, CancellationToken ct = default);
}
