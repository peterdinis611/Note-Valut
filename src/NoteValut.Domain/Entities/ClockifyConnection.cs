using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class ClockifyConnection : Entity
{
    public string ProtectedApiKey { get; set; } = string.Empty;
    public string ClockifyUserId { get; set; } = string.Empty;
    public string? DisplayName { get; set; }
    public string? Email { get; set; }
    public string? WorkspaceId { get; set; }
    public string? WorkspaceName { get; set; }
    public string? ProjectId { get; set; }
    public string? ProjectName { get; set; }
    public DateTimeOffset? ConnectedAt { get; set; }
    public string? LastError { get; set; }
    public Guid? RunningTaskId { get; set; }
    public string? RunningEntryId { get; set; }
    public DateTimeOffset? RunningStartedAt { get; set; }
}
