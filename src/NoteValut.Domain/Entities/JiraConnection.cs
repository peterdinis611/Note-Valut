using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class JiraConnection : Entity
{
    public string SiteUrl { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string ProtectedApiToken { get; set; } = string.Empty;
    public string? DisplayName { get; set; }
    public string? AccountId { get; set; }
    public string? ProjectKey { get; set; }
    public DateTimeOffset? ConnectedAt { get; set; }
    public DateTimeOffset? LastSyncAt { get; set; }
    public string? LastError { get; set; }
}
