namespace NoteValut.Application.Common;

public static class VaultRoles
{
    public const string User = "User";
    public const string Admin = "Admin";
    public const string SuperAdmin = "SuperAdmin";

    public static readonly string[] All = [User, Admin, SuperAdmin];

    public static bool IsKnown(string? role) =>
        All.Contains(role, StringComparer.Ordinal);

    public static bool CanManageAccess(IEnumerable<string> roles) =>
        roles.Any(role => role is Admin or SuperAdmin);

    public static bool IsSuperAdmin(IEnumerable<string> roles) =>
        roles.Contains(SuperAdmin, StringComparer.Ordinal);
}
