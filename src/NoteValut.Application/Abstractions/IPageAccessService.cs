using NoteValut.Application.Dtos;

namespace NoteValut.Application.Abstractions;

public interface IPageAccessService
{
    Task EnsureDefaultsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<string>> GetRolesAsync(string userId, CancellationToken ct = default);
    Task<bool> CanManageAccessAsync(string userId, CancellationToken ct = default);
    Task<bool> CanAccessPageAsync(string userId, string pageId, CancellationToken ct = default);
    Task<bool> CanAccessPathAsync(string userId, string path, CancellationToken ct = default);
    Task<IReadOnlySet<string>> AllowedPagesAsync(string userId, CancellationToken ct = default);
    Task<AccessBoardDto> GetBoardAsync(string actorId, string? search = null, CancellationToken ct = default);
    Task SetAccountRoleAsync(string actorId, string targetId, string role, bool assigned, CancellationToken ct = default);
    Task SetPageGrantAsync(string actorId, string pageId, string role, bool allowed, CancellationToken ct = default);
    Task<string> CreateCustomRoleAsync(string actorId, string name, CancellationToken ct = default);
    Task<string> RenameCustomRoleAsync(string actorId, string name, string nextName, CancellationToken ct = default);
    Task DeleteCustomRoleAsync(string actorId, string name, CancellationToken ct = default);
    Task<AccessBoardDto> GetConsoleBoardAsync(bool super, string? search = null, CancellationToken ct = default);
    Task SetConsoleAccountRoleAsync(bool super, string targetId, string role, bool assigned, CancellationToken ct = default);
    Task SetConsolePageGrantAsync(bool super, string pageId, string role, bool allowed, CancellationToken ct = default);
    Task<string> CreateConsoleCustomRoleAsync(string name, CancellationToken ct = default);
    Task<string> RenameConsoleCustomRoleAsync(string name, string nextName, CancellationToken ct = default);
    Task DeleteConsoleCustomRoleAsync(string name, CancellationToken ct = default);
}
