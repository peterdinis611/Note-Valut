using NoteValut.Application.Dtos;

namespace NoteValut.Application.Abstractions;

public interface IAccountInviteService
{
    Task<IReadOnlyList<InviteDto>> ListAsync(string actorId, CancellationToken ct = default);
    Task<InviteDto> CreateAsync(string actorId, string email, string role, string publicBase, string language, CancellationToken ct = default);
    Task RevokeAsync(string actorId, Guid id, CancellationToken ct = default);
    Task<OpenInviteDto?> FindOpenAsync(string? token, CancellationToken ct = default);
    Task AcceptAsync(string token, string userId, string email, CancellationToken ct = default);
    Task<IReadOnlyList<InviteDto>> ListConsoleAsync(CancellationToken ct = default);
    Task<InviteDto> CreateConsoleAsync(string actorId, bool super, string email, string role, string publicBase, string language, CancellationToken ct = default);
    Task RevokeConsoleAsync(Guid id, CancellationToken ct = default);
}
