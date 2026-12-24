using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Dtos;
using NoteValut.Infrastructure.Data;

namespace NoteValut.Infrastructure.Services;

public sealed class TrashService(NoteValutDbContext db, INoteFileService files) : ITrashService
{
    public async Task<IReadOnlyList<TrashItemDto>> ListAsync(string userId, CancellationToken ct = default)
    {
        var trashedNotes = await db.Notes.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(note => note.UserId == userId && note.DeletedAt != null)
            .Select(note => new { note.Id, note.Title, note.DeletedAt, note.ParentId })
            .ToListAsync(ct);
        var trashedIds = trashedNotes.Select(note => note.Id).ToHashSet();
        var notes = trashedNotes
            .Where(note => note.ParentId is not { } parentId || !trashedIds.Contains(parentId))
            .Select(note => new TrashItemDto("note", note.Id, note.Title, note.DeletedAt!.Value, null))
            .ToList();
        var tasks = await db.Tasks.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(task => task.UserId == userId && task.DeletedAt != null)
            .Select(task => new TrashItemDto("task", task.Id, task.Title, task.DeletedAt!.Value, null))
            .ToListAsync(ct);
        var events = await db.Events.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.UserId == userId && item.DeletedAt != null)
            .Select(item => new TrashItemDto("event", item.Id, item.Title, item.DeletedAt!.Value, null))
            .ToListAsync(ct);
        var trips = await db.Trips.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.UserId == userId && item.DeletedAt != null)
            .Select(item => new TrashItemDto("trip", item.Id, item.Title, item.DeletedAt!.Value, item.Destination))
            .ToListAsync(ct);
        var databases = await db.Databases.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.UserId == userId && item.DeletedAt != null)
            .Select(item => new TrashItemDto("database", item.Id, item.Title, item.DeletedAt!.Value, null))
            .ToListAsync(ct);

        return notes.Concat(tasks).Concat(events).Concat(trips).Concat(databases)
            .OrderByDescending(item => item.DeletedAt)
            .ThenBy(item => item.Title)
            .ToList();
    }

    public async Task<bool> RestoreAsync(string userId, string kind, Guid id, CancellationToken ct = default)
    {
        return kind switch
        {
            "note" => await RestoreNoteAsync(userId, id, ct),
            "task" => await RestoreTaskAsync(userId, id, ct),
            "event" => await RestoreEventAsync(userId, id, ct),
            "trip" => await RestoreTripAsync(userId, id, ct),
            "database" => await RestoreDatabaseAsync(userId, id, ct),
            _ => false
        };
    }

    public async Task<bool> PurgeAsync(string userId, string kind, Guid id, CancellationToken ct = default)
    {
        return kind switch
        {
            "note" => await PurgeNoteAsync(userId, id, ct),
            "task" => await PurgeTaskAsync(userId, id, ct),
            "event" => await PurgeEventAsync(userId, id, ct),
            "trip" => await PurgeTripAsync(userId, id, ct),
            "database" => await PurgeDatabaseAsync(userId, id, ct),
            _ => false
        };
    }

    public async Task<int> EmptyAsync(string userId, CancellationToken ct = default)
    {
        var items = await ListAsync(userId, ct);
        var count = 0;
        foreach (var item in items)
        {
            if (await PurgeAsync(userId, item.Kind, item.Id, ct))
            {
                count++;
            }
        }

        return count;
    }

    private async Task<bool> RestoreNoteAsync(string userId, Guid id, CancellationToken ct)
    {
        var note = await db.Notes.IgnoreQueryFilters()
            .FirstOrDefaultAsync(item => item.UserId == userId && item.Id == id && item.DeletedAt != null, ct);
        if (note is null)
        {
            return false;
        }

        var stamp = note.DeletedAt;
        var tree = await db.Notes.IgnoreQueryFilters()
            .Where(item => item.UserId == userId && item.DeletedAt == stamp)
            .ToListAsync(ct);
        var ids = tree.Select(item => item.Id).ToHashSet();
        if (!ids.Contains(note.Id))
        {
            tree = [note];
            ids.Add(note.Id);
        }

        if (note.ParentId is { } parentId)
        {
            var parentLive = await db.Notes.AnyAsync(item => item.UserId == userId && item.Id == parentId, ct);
            if (!parentLive && !ids.Contains(parentId))
            {
                note.ParentId = null;
            }
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var item in tree.Where(item => item.Id == note.Id || IsUnder(item, note.Id, tree)))
        {
            item.DeletedAt = null;
            item.UpdatedAt = now;
        }

        await db.SaveChangesAsync(ct);
        return true;
    }

    private static bool IsUnder(Domain.Entities.Note item, Guid rootId, List<Domain.Entities.Note> tree)
    {
        var parentId = item.ParentId;
        var guard = 0;
        while (parentId is { } current && guard++ < 32)
        {
            if (current == rootId)
            {
                return true;
            }

            parentId = tree.FirstOrDefault(candidate => candidate.Id == current)?.ParentId;
        }

        return false;
    }

    private async Task<bool> RestoreTaskAsync(string userId, Guid id, CancellationToken ct)
    {
        var task = await db.Tasks.IgnoreQueryFilters()
            .FirstOrDefaultAsync(item => item.UserId == userId && item.Id == id && item.DeletedAt != null, ct);
        if (task is null)
        {
            return false;
        }

        task.DeletedAt = null;
        task.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task<bool> RestoreEventAsync(string userId, Guid id, CancellationToken ct)
    {
        var item = await db.Events.IgnoreQueryFilters()
            .FirstOrDefaultAsync(row => row.UserId == userId && row.Id == id && row.DeletedAt != null, ct);
        if (item is null)
        {
            return false;
        }

        item.DeletedAt = null;
        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task<bool> PurgeNoteAsync(string userId, Guid id, CancellationToken ct)
    {
        var note = await db.Notes.IgnoreQueryFilters()
            .FirstOrDefaultAsync(item => item.UserId == userId && item.Id == id && item.DeletedAt != null, ct);
        if (note is null)
        {
            return false;
        }

        var tree = await db.Notes.IgnoreQueryFilters()
            .Where(item => item.UserId == userId && item.DeletedAt != null)
            .ToListAsync(ct);
        var doomed = tree.Where(item => item.Id == note.Id || IsUnder(item, note.Id, tree)).ToList();
        var doomedIds = doomed.Select(item => item.Id).ToList();
        foreach (var item in doomed)
        {
            await files.DeleteForNoteAsync(userId, item.Id, ct);
            item.ParentId = null;
        }

        var links = await db.NoteLinks.IgnoreQueryFilters()
            .Where(link => doomedIds.Contains(link.SourceId) || doomedIds.Contains(link.TargetId))
            .ToListAsync(ct);
        db.NoteLinks.RemoveRange(links);

        var revisions = await db.NoteRevisions.IgnoreQueryFilters()
            .Where(revision => doomedIds.Contains(revision.NoteId))
            .ToListAsync(ct);
        db.NoteRevisions.RemoveRange(revisions);

        await db.SaveChangesAsync(ct);
        db.Notes.RemoveRange(doomed);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task<bool> PurgeTaskAsync(string userId, Guid id, CancellationToken ct)
    {
        var task = await db.Tasks.IgnoreQueryFilters()
            .Include(item => item.Subtasks)
            .Include(item => item.TaskTags)
            .FirstOrDefaultAsync(item => item.UserId == userId && item.Id == id && item.DeletedAt != null, ct);
        if (task is null)
        {
            return false;
        }

        var logs = await db.ClockifyTimeLogs.Where(item => item.UserId == userId && item.TaskId == id).ToListAsync(ct);
        if (logs.Count > 0)
        {
            db.ClockifyTimeLogs.RemoveRange(logs);
        }

        db.Tasks.Remove(task);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task<bool> RestoreTripAsync(string userId, Guid id, CancellationToken ct)
    {
        var item = await db.Trips.IgnoreQueryFilters()
            .FirstOrDefaultAsync(row => row.UserId == userId && row.Id == id && row.DeletedAt != null, ct);
        if (item is null)
        {
            return false;
        }

        item.DeletedAt = null;
        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task<bool> PurgeEventAsync(string userId, Guid id, CancellationToken ct)
    {
        var item = await db.Events.IgnoreQueryFilters()
            .Include(row => row.EventTags)
            .FirstOrDefaultAsync(row => row.UserId == userId && row.Id == id && row.DeletedAt != null, ct);
        if (item is null)
        {
            return false;
        }

        db.Events.Remove(item);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task<bool> PurgeTripAsync(string userId, Guid id, CancellationToken ct)
    {
        var item = await db.Trips.IgnoreQueryFilters()
            .Include(row => row.Stops)
            .Include(row => row.PackItems)
            .FirstOrDefaultAsync(row => row.UserId == userId && row.Id == id && row.DeletedAt != null, ct);
        if (item is null)
        {
            return false;
        }

        db.Trips.Remove(item);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task<bool> RestoreDatabaseAsync(string userId, Guid id, CancellationToken ct)
    {
        var item = await db.Databases.IgnoreQueryFilters()
            .FirstOrDefaultAsync(row => row.UserId == userId && row.Id == id && row.DeletedAt != null, ct);
        if (item is null)
        {
            return false;
        }

        item.DeletedAt = null;
        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task<bool> PurgeDatabaseAsync(string userId, Guid id, CancellationToken ct)
    {
        var item = await db.Databases.IgnoreQueryFilters()
            .Include(row => row.Properties)
            .Include(row => row.Rows)
            .FirstOrDefaultAsync(row => row.UserId == userId && row.Id == id && row.DeletedAt != null, ct);
        if (item is null)
        {
            return false;
        }

        db.Databases.Remove(item);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
