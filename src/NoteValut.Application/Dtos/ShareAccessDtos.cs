namespace NoteValut.Application.Dtos;

public sealed record ContentAccessDto(
    string OwnerId,
    string OwnerName,
    bool CanEdit,
    bool Shared);

public sealed record ContentShareGrantDto(
    string Role,
    bool CanEdit);

public sealed record SharedItemDto(
    Guid Id,
    string Kind,
    string Title,
    string OwnerName,
    bool CanEdit,
    DateTimeOffset UpdatedAt);

public sealed record SetContentShareRequest(
    string Role,
    bool CanEdit,
    bool Assigned);

public sealed record RenameCustomRoleRequest(string Name);

public sealed record InviteAccountRequest(string Email, string Role);

public sealed record InviteDto(
    Guid Id,
    string Email,
    string Role,
    DateTimeOffset ExpiresAt);

public sealed record OpenInviteDto(
    string Email,
    string Role,
    string Token);
