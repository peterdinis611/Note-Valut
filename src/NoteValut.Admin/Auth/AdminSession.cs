namespace NoteValut.Admin.Auth;

public sealed class AdminSession
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string OperatorId { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public string Ip { get; set; } = string.Empty;

    public bool IsActive => RevokedAtUtc is null && ExpiresAtUtc > DateTime.UtcNow;
}
