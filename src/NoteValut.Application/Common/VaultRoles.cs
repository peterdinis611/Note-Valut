namespace NoteValut.Application.Common;

public static class VaultRoles
{
    public const string User = "User";
    public const string Admin = "Admin";
    public const string SuperAdmin = "SuperAdmin";
    public const int CustomNameMax = 32;
    public const int CustomRoleLimit = 16;

    public static readonly string[] All = [User, Admin, SuperAdmin];

    public static bool IsBuiltIn(string? role) =>
        All.Contains(role, StringComparer.Ordinal);

    public static bool IsKnown(string? role) => IsBuiltIn(role);

    public static string? NormalizeCustomName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var trimmed = string.Join(" ", name.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (trimmed.Length is < 2 or > CustomNameMax)
        {
            return null;
        }

        foreach (var ch in trimmed)
        {
            if (!char.IsLetterOrDigit(ch) && ch is not (' ' or '-' or '_'))
            {
                return null;
            }
        }

        return IsBuiltInName(trimmed) ? null : trimmed;
    }

    public static bool IsBuiltInName(string? role) =>
        All.Any(item => string.Equals(item, role, StringComparison.OrdinalIgnoreCase));

    public static bool CanManageAccess(IEnumerable<string> roles) =>
        roles.Any(role => role is Admin or SuperAdmin);

    public static bool IsSuperAdmin(IEnumerable<string> roles) =>
        roles.Contains(SuperAdmin, StringComparer.Ordinal);
}
