namespace NoteValut.Application.Dtos;

public sealed record VaultAccountDto(
    string Id,
    string Email,
    string DisplayName,
    IReadOnlyList<string> Roles);

public sealed record PageGrantDto(
    string PageId,
    string Role,
    bool Allowed,
    bool Locked);

public sealed record AccessBoardDto(
    IReadOnlyList<VaultAccountDto> Accounts,
    IReadOnlyList<PageGrantDto> Grants,
    bool CanGrantSuperAdmin,
    IReadOnlyList<string> CustomRoles);

public sealed record CreateCustomRoleRequest(string Name);

public sealed record SetPageGrantRequest(string PageId, string Role, bool Allowed);

public sealed record SetAccountRoleRequest(string Role, bool Assigned);
