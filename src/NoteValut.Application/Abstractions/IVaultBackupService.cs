namespace NoteValut.Application.Abstractions;

public interface IVaultBackupService
{
    Task<byte[]> ExportAsync(string userId, CancellationToken ct = default);
    Task RestoreAsync(string userId, Stream zip, CancellationToken ct = default);
    Task WipeAsync(string userId, CancellationToken ct = default);
}
