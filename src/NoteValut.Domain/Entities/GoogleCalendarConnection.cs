using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class GoogleCalendarConnection : Entity
{
    public string ClientId { get; set; } = string.Empty;
    public string ProtectedClientSecret { get; set; } = string.Empty;
    public string? ProtectedRefreshToken { get; set; }
    public string? ProtectedAccessToken { get; set; }
    public DateTimeOffset? AccessTokenExpiresAt { get; set; }
    public string? AccountEmail { get; set; }
    public string CalendarIds { get; set; } = "[\"primary\"]";
    public DateTimeOffset? ConnectedAt { get; set; }
    public DateTimeOffset? LastSyncAt { get; set; }
    public string? LastError { get; set; }
}
