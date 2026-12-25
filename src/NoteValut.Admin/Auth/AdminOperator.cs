namespace NoteValut.Admin.Auth;

public sealed class AdminOperator
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Email { get; set; } = string.Empty;
    public string NormalizedEmail { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");
    public string Role { get; set; } = AdminRoles.Admin;
    public int AccessFailedCount { get; set; }
    public DateTime? LockoutEndUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginUtc { get; set; }
    public string LastLoginIp { get; set; } = string.Empty;
    public DateTime? LastFailedUtc { get; set; }

    public bool IsLocked => LockoutEndUtc is { } end && end > DateTime.UtcNow;
    public bool IsSuper => string.Equals(Role, AdminRoles.SuperAdmin, StringComparison.Ordinal);
}

public static class AdminRoles
{
    public const string Admin = "Admin";
    public const string SuperAdmin = "SuperAdmin";

    public static bool IsKnown(string? role) =>
        role is Admin or SuperAdmin;
}
