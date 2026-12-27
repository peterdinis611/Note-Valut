namespace NoteValut.Application.Abstractions;

public interface IAlertRecipientSource
{
    Task<IReadOnlyList<string>> ListAsync(CancellationToken ct = default);
}
