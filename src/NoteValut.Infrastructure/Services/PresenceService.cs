using System.Collections.Concurrent;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Dtos;

namespace NoteValut.Infrastructure.Services;

public sealed class PresenceService : IPresenceService
{
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(20);
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, PresenceSeatDto>> rooms = new();

    public IReadOnlyList<PresenceSeatDto> List(string kind, Guid id)
    {
        var room = rooms.GetOrAdd(Key(kind, id), _ => new ConcurrentDictionary<string, PresenceSeatDto>());
        var cutoff = DateTimeOffset.UtcNow - Fresh;
        foreach (var pair in room)
        {
            if (pair.Value.SeenAt < cutoff)
            {
                room.TryRemove(pair.Key, out _);
            }
        }

        return room.Values.OrderBy(seat => seat.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public void Beat(string kind, Guid id, string userId, string name, bool editing)
    {
        var room = rooms.GetOrAdd(Key(kind, id), _ => new ConcurrentDictionary<string, PresenceSeatDto>());
        room[userId] = new PresenceSeatDto(userId, name, editing, DateTimeOffset.UtcNow);
    }

    private static string Key(string kind, Guid id) => kind + ":" + id.ToString("D");
}
