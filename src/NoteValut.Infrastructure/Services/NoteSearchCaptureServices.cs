using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Entities;
using NoteValut.Domain.Enums;
using NoteValut.Domain.Rules;
using NoteValut.Application.Validation;
using NoteValut.Infrastructure.Data;

namespace NoteValut.Infrastructure.Services;

public sealed class NoteService(NoteValutDbContext db, INoteFileService files) : INoteService
{
    public async Task<IReadOnlyList<NoteListItemDto>> ListAsync(string userId, NoteQuery query, CancellationToken ct = default)
    {
        var limit = Math.Clamp(query.Limit, 1, 80);
        var q = db.Notes.AsNoTracking().Include(n => n.Blocks).Include(n => n.Folder).Where(n => n.UserId == userId);

        if (query.FolderId is { } folderId)
        {
            q = q.Where(n => n.FolderId == folderId);
        }

        var searchErrors = new List<string>();
        var term = PlannerRules.NormalizeSearch(query.Search, searchErrors);
        PlannerRules.Ensure(searchErrors);

        // SQLite cannot ORDER BY DateTimeOffset; sort in memory for a personal vault.
        var notes = await q.ToListAsync(ct);
        if (term is not null)
        {
            notes = notes.Where(n =>
                n.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                || NoteHtml.PlainText(NoteHtml.Resolve(n.Content, n.Blocks)).Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return notes
            .OrderByDescending(n => n.UpdatedAt)
            .Take(limit)
            .Select(n => new NoteListItemDto(
                n.Id,
                n.Title,
                n.FolderId,
                n.UpdatedAt,
                NoteHtml.Preview(
                    NoteHtml.Resolve(n.Content, n.Blocks),
                    n.Blocks.OrderBy(b => b.SortOrder).Select(b => b.Text).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))),
                n.Folder?.Name))
            .ToList();
    }

    public async Task<NoteDto?> GetAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var note = await db.Notes
            .AsNoTracking()
            .Include(n => n.Blocks)
            .FirstOrDefaultAsync(n => n.UserId == userId && n.Id == id, ct);
        return note is null ? null : Map(note);
    }

    public async Task<NoteDto> CreateAsync(string userId, CreateNoteRequest request, CancellationToken ct = default)
    {
        var errors = new List<string>();
        var title = PlannerRules.NoteTitle(request.Title, errors);
        PlannerRules.Ensure(errors);
        await EnsureFolderAsync(userId, request.FolderId, ct);

        var note = new Note
        {
            UserId = userId,
            Title = title,
            FolderId = request.FolderId,
            Content = "<p></p>"
        };
        note.Blocks.Add(new NoteBlock { Note = note, Kind = NoteBlockKind.Paragraph, Text = string.Empty, SortOrder = 0 });
        db.Notes.Add(note);
        await db.SaveChangesAsync(ct);
        return Map(note);
    }

    public async Task<NoteDto?> SaveAsync(string userId, Guid id, SaveNoteRequest request, CancellationToken ct = default)
    {
        var note = await db.Notes.Include(n => n.Blocks).FirstOrDefaultAsync(n => n.UserId == userId && n.Id == id, ct);
        if (note is null)
        {
            return null;
        }

        var errors = new List<string>();
        var title = PlannerRules.NoteTitle(request.Title, errors);
        PlannerRules.ValidateBlocks(request.Blocks, errors);
        var content = PlannerRules.ValidateContent(request.Content, errors);
        PlannerRules.Ensure(errors);
        await EnsureFolderAsync(userId, request.FolderId, ct);

        note.Title = title;
        note.FolderId = request.FolderId;
        note.UpdatedAt = DateTimeOffset.UtcNow;

        var incomingBlocks = request.Blocks is null || request.Blocks.Count == 0
            ? [new SaveNoteBlockRequest(null, NoteBlockKind.Paragraph, string.Empty, false, 0)]
            : request.Blocks.OrderBy(b => b.SortOrder).ToList();

        note.Content = content is null
            ? NoteHtml.FromBlocks(incomingBlocks.Select(b => new NoteBlock
            {
                Kind = b.Kind,
                Text = b.Text ?? "",
                IsChecked = b.IsChecked,
                SortOrder = b.SortOrder
            }))
            : NoteHtmlSanitizer.Clean(content);

        db.NoteBlocks.RemoveRange(note.Blocks.ToList());
        await db.SaveChangesAsync(ct);

        var plain = NoteHtml.PlainText(note.Content);
        db.NoteBlocks.Add(new NoteBlock
        {
            NoteId = note.Id,
            Kind = NoteBlockKind.Paragraph,
            Text = plain.Length > PlannerRules.NoteBlockTextMax ? plain[..PlannerRules.NoteBlockTextMax] : plain,
            IsChecked = false,
            SortOrder = 0
        });

        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var note = await db.Notes.FirstOrDefaultAsync(n => n.UserId == userId && n.Id == id, ct);
        if (note is null)
        {
            return false;
        }

        await files.DeleteForNoteAsync(userId, id, ct);
        db.Notes.Remove(note);
        await db.SaveChangesAsync(ct);
        return true;
    }

    internal static NoteDto Map(Note note) => new(
        note.Id,
        note.Title,
        note.FolderId,
        note.UpdatedAt,
        note.Blocks.OrderBy(b => b.SortOrder).Select(b => new NoteBlockDto(b.Id, b.Kind, b.Text, b.IsChecked, b.SortOrder)).ToList(),
        NoteHtml.Resolve(note.Content, note.Blocks));

    private async Task EnsureFolderAsync(string userId, Guid? folderId, CancellationToken ct)
    {
        if (folderId is { } id &&
            !await db.Folders.AnyAsync(f => f.UserId == userId && f.Id == id, ct))
        {
            throw new ValidationException("That folder does not exist.");
        }
    }
}

public sealed class FolderService(NoteValutDbContext db) : IFolderService
{
    public async Task<IReadOnlyList<FolderDto>> ListAsync(string userId, CancellationToken ct = default)
    {
        return await db.Folders.AsNoTracking()
            .Where(f => f.UserId == userId)
            .OrderBy(f => f.Name)
            .Select(f => new FolderDto(f.Id, f.Name, f.ParentId, f.Kind))
            .ToListAsync(ct);
    }

    public async Task<FolderDto> CreateAsync(string userId, CreateFolderRequest request, CancellationToken ct = default)
    {
        var errors = new List<string>();
        var name = PlannerRules.RequireFolderName(request.Name, errors);
        PlannerRules.ValidateFolderKind(request.Kind, errors);
        PlannerRules.Ensure(errors);

        if (request.ParentId is { } parentId &&
            !await db.Folders.AnyAsync(f => f.UserId == userId && f.Id == parentId, ct))
        {
            throw new ValidationException("That parent folder does not exist.");
        }

        var taken = await db.Folders.AnyAsync(
            f => f.UserId == userId && f.Name.ToLower() == name.ToLower(),
            ct);
        if (taken)
        {
            throw new ValidationException("A folder with that name already exists.");
        }

        var folder = new Folder
        {
            UserId = userId,
            Name = name,
            ParentId = request.ParentId,
            Kind = request.Kind
        };
        db.Folders.Add(folder);
        await db.SaveChangesAsync(ct);
        return new FolderDto(folder.Id, folder.Name, folder.ParentId, folder.Kind);
    }
}

public sealed class TagService(NoteValutDbContext db) : ITagService
{
    public async Task<IReadOnlyList<TagDto>> ListAsync(string userId, CancellationToken ct = default)
    {
        return await db.Tags.AsNoTracking()
            .Where(t => t.UserId == userId)
            .OrderBy(t => t.Name)
            .Select(t => new TagDto(t.Id, t.Name, t.Color))
            .ToListAsync(ct);
    }
}

public sealed class HabitService(NoteValutDbContext db) : IHabitService
{
    public async Task<IReadOnlyList<HabitTodayDto>> ListForDateAsync(string userId, DateOnly date, CancellationToken ct = default)
    {
        var habits = await db.Habits.AsNoTracking()
            .Include(h => h.Checks)
            .Where(h => h.UserId == userId && h.IsActive)
            .OrderBy(h => h.Title)
            .ToListAsync(ct);

        return habits
            .Where(h => RecurrenceRules.OccursOn(h, date))
            .Select(h => new HabitTodayDto(
                h.Id,
                h.Title,
                h.Priority,
                h.Recurrence,
                h.Checks.Any(c => c.Date == date)))
            .ToList();
    }

    public async Task<HabitTodayDto?> ToggleAsync(string userId, Guid habitId, DateOnly date, CancellationToken ct = default)
    {
        var habit = await db.Habits.Include(h => h.Checks).FirstOrDefaultAsync(h => h.UserId == userId && h.Id == habitId, ct);
        if (habit is null || !RecurrenceRules.OccursOn(habit, date))
        {
            return null;
        }

        var existing = habit.Checks.FirstOrDefault(c => c.Date == date);
        if (existing is null)
        {
            db.HabitChecks.Add(new HabitCheck { HabitId = habit.Id, Date = date });
        }
        else
        {
            db.HabitChecks.Remove(existing);
        }

        await db.SaveChangesAsync(ct);
        var done = existing is null;
        return new HabitTodayDto(habit.Id, habit.Title, habit.Priority, habit.Recurrence, done);
    }
}

public sealed class SearchService(NoteValutDbContext db) : ISearchService
{
    public async Task<IReadOnlyList<SearchHitDto>> SearchAsync(string userId, SearchQuery query, CancellationToken ct = default)
    {
        var errors = new List<string>();
        var term = PlannerRules.NormalizeSearch(query.Term, errors) ?? "";
        PlannerRules.Ensure(errors);
        if (term.Length == 0)
        {
            return [];
        }

        var limit = Math.Clamp(query.Limit, 1, 40);
        var tasks = await db.Tasks.AsNoTracking()
            .Where(t => t.UserId == userId && t.Title.Contains(term))
            .OrderBy(t => t.Title)
            .Take(limit)
            .Select(t => new SearchHitDto("task", t.Id, t.Title, t.Status.ToString()))
            .ToListAsync(ct);

        var events = (await db.Events.AsNoTracking()
            .Where(e => e.UserId == userId && e.Title.Contains(term))
            .ToListAsync(ct))
            .OrderBy(e => e.Start)
            .Take(limit)
            .Select(e => new SearchHitDto("event", e.Id, e.Title, e.Start.ToString("g")))
            .ToList();

        var notes = (await db.Notes.AsNoTracking()
            .Include(n => n.Blocks)
            .Where(n => n.UserId == userId)
            .ToListAsync(ct))
            .Where(n =>
                n.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                || NoteHtml.PlainText(NoteHtml.Resolve(n.Content, n.Blocks)).Contains(term, StringComparison.OrdinalIgnoreCase))
            .OrderBy(n => n.Title)
            .Take(limit)
            .Select(n => new SearchHitDto("note", n.Id, n.Title, NoteHtml.Preview(NoteHtml.Resolve(n.Content, n.Blocks))))
            .ToList();

        var diagrams = await db.Diagrams.AsNoTracking()
            .Where(d => d.UserId == userId)
            .ToListAsync(ct);
        var diagramHits = diagrams
            .Where(d => d.Title.Contains(query.Term, StringComparison.OrdinalIgnoreCase))
            .OrderBy(d => d.Title)
            .Take(limit)
            .Select(d => new SearchHitDto("diagram", d.Id, d.Title, DiagramRules.Preview(d.Graph)))
            .ToList();

        return tasks.Concat(events).Concat(notes).Concat(diagramHits).Take(limit).ToList();
    }

    public async Task<IReadOnlyList<SearchCatalogItemDto>> CatalogAsync(string userId, CancellationToken ct = default)
    {
        var tasks = await db.Tasks.AsNoTracking()
            .Where(t => t.UserId == userId)
            .Select(t => new SearchCatalogItemDto("task", t.Id, t.Title, t.Status.ToString(), t.Description))
            .ToListAsync(ct);

        var events = (await db.Events.AsNoTracking()
            .Where(e => e.UserId == userId)
            .ToListAsync(ct))
            .Select(e => new SearchCatalogItemDto("event", e.Id, e.Title, e.Start.ToString("g"), e.Description))
            .ToList();

        var notes = await db.Notes.AsNoTracking()
            .Include(n => n.Blocks)
            .Where(n => n.UserId == userId)
            .ToListAsync(ct);

        var noteItems = notes.Select(n =>
        {
            var html = NoteHtml.Resolve(n.Content, n.Blocks);
            var preview = NoteHtml.Preview(html, n.Blocks.OrderBy(b => b.SortOrder).Select(b => b.Text).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)));
            return new SearchCatalogItemDto("note", n.Id, n.Title, preview, NoteHtml.PlainText(html));
        });

        var diagrams = await db.Diagrams.AsNoTracking()
            .Where(d => d.UserId == userId)
            .ToListAsync(ct);
        var diagramItems = diagrams.Select(d => new SearchCatalogItemDto("diagram", d.Id, d.Title, DiagramRules.Preview(d.Graph), d.Title));

        return tasks.Concat(events).Concat(noteItems).Concat(diagramItems).ToList();
    }
}

public sealed class CaptureService(ITaskService tasks, IEventService events, INoteService notes) : ICaptureService
{
    public async Task<SearchHitDto> CaptureAsync(string userId, CaptureRequest request, CancellationToken ct = default)
    {
        var errors = new List<string>();
        PlannerRules.ValidateCapture(request, errors);
        PlannerRules.Ensure(errors);

        var kind = request.Kind.Trim().ToLowerInvariant();
        var title = request.Title.Trim();

        return kind switch
        {
            "task" => await CaptureTask(userId, request, title, ct),
            "event" => await CaptureEvent(userId, request, title, ct),
            "note" => await CaptureNote(userId, title, ct),
            _ => throw new ValidationException("Create a task, event, or page.")
        };
    }

    private async Task<SearchHitDto> CaptureTask(string userId, CaptureRequest request, string title, CancellationToken ct)
    {
        var created = await tasks.CreateAsync(userId, new CreateTaskRequest(title, request.Description, request.DueDate, request.Priority, null, null), ct);
        return new SearchHitDto("task", created.Id, created.Title, created.Status.ToString());
    }

    private async Task<SearchHitDto> CaptureEvent(string userId, CaptureRequest request, string title, CancellationToken ct)
    {
        var start = request.Start ?? DateTimeOffset.Now;
        var end = request.End ?? start.AddHours(1);
        var created = await events.CreateAsync(userId, new CreateEventRequest(title, start, end, request.Description, null, null), ct);
        return new SearchHitDto("event", created.Id, created.Title, created.Start.ToString("g"));
    }

    private async Task<SearchHitDto> CaptureNote(string userId, string title, CancellationToken ct)
    {
        var created = await notes.CreateAsync(userId, new CreateNoteRequest(title, null), ct);
        return new SearchHitDto("note", created.Id, created.Title, null);
    }
}
