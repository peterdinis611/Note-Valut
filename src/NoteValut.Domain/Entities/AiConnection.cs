using NoteValut.Domain.Common;

namespace NoteValut.Domain.Entities;

public class AiConnection : Entity
{
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    public string Model { get; set; } = "gpt-4o-mini";
    public string ProtectedApiKey { get; set; } = string.Empty;
    public DateTimeOffset? ConnectedAt { get; set; }
    public string? LastError { get; set; }
}
