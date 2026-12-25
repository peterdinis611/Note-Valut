using NoteValut.Application.Dtos;

namespace NoteValut.Application.Abstractions;

public interface IContentShareService
{
    Task<ContentAccessDto?> OpenAsync(string viewerId, string kind, Guid itemId, CancellationToken ct = default);
    Task<IReadOnlyList<ContentShareGrantDto>> ListGrantsAsync(string ownerId, string kind, Guid itemId, CancellationToken ct = default);
    Task SetGrantAsync(string ownerId, string kind, Guid itemId, string role, bool canEdit, bool assigned, CancellationToken ct = default);
    Task<IReadOnlyList<SharedItemDto>> ListIncomingAsync(string viewerId, string kind, CancellationToken ct = default);
    Task<IReadOnlyList<string>> ShareRolesAsync(CancellationToken ct = default);
    Task<bool> CanOpenNoteFileAsync(string viewerId, Guid fileId, CancellationToken ct = default);
    Task<bool> CanOpenVaultFileAsync(string viewerId, Guid fileId, CancellationToken ct = default);
}
