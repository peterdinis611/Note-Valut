using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Entities;
using NoteValut.Domain.Enums;
using NoteValut.Domain.Rules;
using NoteValut.Application.Validation;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Validation;

namespace NoteValut.Infrastructure.Services;

public sealed class NoteService(NoteValutDbContext db, INoteFileService files, RequestGuard validation) : INoteService
{
    public async Task<IReadOnlyList<NoteListItemDto>> ListAsync(string userId, NoteQuery query, CancellationToken ct = default)
    {
        var limit = Math.Clamp(query.Limit, 1, 80);
        var notes = await QueryListedAsync(userId, query, ct);
        return notes
            .OrderByDescending(n => n.UpdatedAt)
            .Take(limit)
            .Select(ToListItem)
            .ToList();
    }

    public async Task<PagedResult<NoteListItemDto>> ListPagedAsync(string userId, NoteQuery query, CancellationToken ct = default)
    {
        var size = Math.Clamp(query.PageSize, 1, 80);
        var notes = (await QueryListedAsync(userId, query, ct))
            .OrderByDescending(n => n.UpdatedAt)
            .ToList();
        var total = notes.Count;
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)size));
        var page = Math.Clamp(query.Page, 1, pages);
        return new PagedResult<NoteListItemDto>
        {
            Items = notes.Skip((page - 1) * size).Take(size).Select(ToListItem).ToList(),
            Page = page,
            PageSize = size,
            TotalCount = total
        };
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
        validation.Check(request);
        var title = PlannerRules.NoteTitle(request.Title);
        var folderId = request.FolderId;
        Guid? parentId = request.ParentId;
        if (parentId is { } parent)
        {
            var parentNote = await db.Notes.AsNoTracking().FirstOrDefaultAsync(n => n.UserId == userId && n.Id == parent, ct)
                ?? throw new ValidationException("That parent page does not exist.");
            await EnsureNoteDepthAsync(userId, parent, ct);
            folderId = parentNote.FolderId;
        }

        await EnsureFolderAsync(userId, folderId, ct);

        var html = string.IsNullOrWhiteSpace(request.Content)
            ? "<p></p>"
            : NoteHtmlSanitizer.Clean(request.Content);
        var note = new Note
        {
            UserId = userId,
            Title = title,
            FolderId = folderId,
            ParentId = parentId,
            Content = html
        };
        var plain = NoteHtml.PlainText(html);
        note.Blocks.Add(new NoteBlock
        {
            Note = note,
            Kind = NoteBlockKind.Paragraph,
            Text = plain.Length > PlannerRules.NoteBlockTextMax ? plain[..PlannerRules.NoteBlockTextMax] : plain,
            SortOrder = 0
        });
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

        validation.Check(request);
        var title = PlannerRules.NoteTitle(request.Title);
        var content = PlannerRules.ValidateContent(request.Content);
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

    public async Task<NoteDto?> MoveAsync(string userId, Guid id, Guid? parentId, CancellationToken ct = default)
    {
        var note = await db.Notes.FirstOrDefaultAsync(n => n.UserId == userId && n.Id == id, ct);
        if (note is null)
        {
            return null;
        }

        if (parentId == id)
        {
            throw new ValidationException("A page cannot sit under itself.");
        }

        if (parentId is { } parent)
        {
            var parentNote = await db.Notes.AsNoTracking().FirstOrDefaultAsync(n => n.UserId == userId && n.Id == parent, ct)
                ?? throw new ValidationException("That parent page does not exist.");
            if (await IsDescendantAsync(userId, parent, id, ct))
            {
                throw new ValidationException("A page cannot sit under one of its own pages.");
            }

            await EnsureNoteDepthAsync(userId, parent, ct);
            await EnsureMoveFitsAsync(userId, id, parent, ct);
            note.FolderId = parentNote.FolderId;
        }

        note.ParentId = parentId;
        note.UpdatedAt = DateTimeOffset.UtcNow;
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

        var children = await db.Notes.Where(n => n.UserId == userId && n.ParentId == id).ToListAsync(ct);
        foreach (var child in children)
        {
            child.ParentId = note.ParentId;
            child.UpdatedAt = DateTimeOffset.UtcNow;
        }

        await files.DeleteForNoteAsync(userId, id, ct);
        db.Notes.Remove(note);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<int> DeleteAllAsync(string userId, NoteQuery query, CancellationToken ct = default)
    {
        validation.Check(query);
        var notes = await MatchAsync(userId, query, ct);
        if (notes.Count == 0)
        {
            return 0;
        }

        var deleting = notes.ToDictionary(note => note.Id);
        var ids = deleting.Keys.ToHashSet();
        var remaining = await db.Notes
            .Where(note => note.UserId == userId && note.ParentId != null && ids.Contains(note.ParentId.Value) && !ids.Contains(note.Id))
            .ToListAsync(ct);

        foreach (var child in remaining)
        {
            var parentId = child.ParentId;
            while (parentId is { } current && deleting.TryGetValue(current, out var parent))
            {
                parentId = parent.ParentId;
            }

            child.ParentId = parentId;
            child.UpdatedAt = DateTimeOffset.UtcNow;
        }

        foreach (var note in notes)
        {
            note.ParentId = null;
        }

        await db.SaveChangesAsync(ct);

        foreach (var note in notes)
        {
            await files.DeleteForNoteAsync(userId, note.Id, ct);
        }

        db.Notes.RemoveRange(notes);
        await db.SaveChangesAsync(ct);
        return notes.Count;
    }

    private async Task<List<Note>> QueryListedAsync(string userId, NoteQuery query, CancellationToken ct)
    {
        validation.Check(query);
        var q = db.Notes.AsNoTracking().Include(n => n.Blocks).Include(n => n.Folder).Where(n => n.UserId == userId);

        if (query.UnfiledOnly)
        {
            q = q.Where(n => n.FolderId == null);
        }
        else if (query.FolderId is { } folderId)
        {
            q = q.Where(n => n.FolderId == folderId);
        }

        if (query.ParentId is { } parentId)
        {
            q = q.Where(n => n.ParentId == parentId);
        }
        else if (query.RootsOnly)
        {
            q = q.Where(n => n.ParentId == null);
        }

        // SQLite cannot ORDER BY DateTimeOffset; sort in memory for a personal vault.
        var notes = await q.ToListAsync(ct);
        var term = PlannerRules.NormalizeSearch(query.Search);
        if (term is not null)
        {
            notes = notes.Where(n =>
                n.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                || NoteHtml.PlainText(NoteHtml.Resolve(n.Content, n.Blocks)).Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return notes;
    }

    private static NoteListItemDto ToListItem(Note n) => new(
        n.Id,
        n.Title,
        n.FolderId,
        n.UpdatedAt,
        NoteHtml.Preview(
            NoteHtml.Resolve(n.Content, n.Blocks),
            n.Blocks.OrderBy(b => b.SortOrder).Select(b => b.Text).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))),
        n.Folder?.Name,
        n.ParentId);

    private async Task<List<Note>> MatchAsync(string userId, NoteQuery query, CancellationToken ct)
    {
        var q = db.Notes.Include(n => n.Blocks).Where(n => n.UserId == userId);

        if (query.UnfiledOnly)
        {
            q = q.Where(n => n.FolderId == null);
        }
        else if (query.FolderId is { } folderId)
        {
            q = q.Where(n => n.FolderId == folderId);
        }

        if (query.ParentId is { } parentId)
        {
            q = q.Where(n => n.ParentId == parentId);
        }
        else if (query.RootsOnly)
        {
            q = q.Where(n => n.ParentId == null);
        }

        var notes = await q.ToListAsync(ct);
        var term = PlannerRules.NormalizeSearch(query.Search);
        if (term is not null)
        {
            notes = notes.Where(n =>
                n.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                || NoteHtml.PlainText(NoteHtml.Resolve(n.Content, n.Blocks)).Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return notes;
    }

    internal static NoteDto Map(Note note) => new(
        note.Id,
        note.Title,
        note.FolderId,
        note.UpdatedAt,
        note.Blocks.OrderBy(b => b.SortOrder).Select(b => new NoteBlockDto(b.Id, b.Kind, b.Text, b.IsChecked, b.SortOrder)).ToList(),
        NoteHtml.Resolve(note.Content, note.Blocks),
        note.ParentId);

    private async Task EnsureFolderAsync(string userId, Guid? folderId, CancellationToken ct)
    {
        if (folderId is { } id &&
            !await db.Folders.AnyAsync(f => f.UserId == userId && f.Id == id, ct))
        {
            throw new ValidationException("That folder does not exist.");
        }
    }

    private async Task EnsureNoteDepthAsync(string userId, Guid parentId, CancellationToken ct)
    {
        var depth = 1;
        var current = parentId;
        var seen = new HashSet<Guid>();
        while (true)
        {
            if (!seen.Add(current) || depth >= PlannerRules.NestingMax)
            {
                throw new ValidationException("Pages can sit at most 8 levels deep.");
            }

            var parent = await db.Notes.AsNoTracking()
                .Where(n => n.UserId == userId && n.Id == current)
                .Select(n => n.ParentId)
                .FirstOrDefaultAsync(ct);
            if (parent is null)
            {
                return;
            }

            current = parent.Value;
            depth++;
        }
    }

    private async Task<bool> IsDescendantAsync(string userId, Guid candidateId, Guid ancestorId, CancellationToken ct)
    {
        var current = candidateId;
        var seen = new HashSet<Guid>();
        while (seen.Add(current))
        {
            if (current == ancestorId)
            {
                return true;
            }

            var parent = await db.Notes.AsNoTracking()
                .Where(n => n.UserId == userId && n.Id == current)
                .Select(n => n.ParentId)
                .FirstOrDefaultAsync(ct);
            if (parent is null)
            {
                return false;
            }

            current = parent.Value;
        }

        return true;
    }

    private async Task EnsureMoveFitsAsync(string userId, Guid movingId, Guid parentId, CancellationToken ct)
    {
        var parentDepth = 0;
        var current = parentId;
        var seen = new HashSet<Guid>();
        while (seen.Add(current))
        {
            parentDepth++;
            var parent = await db.Notes.AsNoTracking()
                .Where(n => n.UserId == userId && n.Id == current)
                .Select(n => n.ParentId)
                .FirstOrDefaultAsync(ct);
            if (parent is null)
            {
                break;
            }

            current = parent.Value;
        }

        var height = await NoteHeightAsync(userId, movingId, ct);
        if (parentDepth + height > PlannerRules.NestingMax)
        {
            throw new ValidationException("Pages can sit at most 8 levels deep.");
        }
    }

    private async Task<int> NoteHeightAsync(string userId, Guid id, CancellationToken ct)
    {
        var children = await db.Notes.AsNoTracking()
            .Where(n => n.UserId == userId && n.ParentId == id)
            .Select(n => n.Id)
            .ToListAsync(ct);
        var height = 1;
        foreach (var child in children)
        {
            height = Math.Max(height, 1 + await NoteHeightAsync(userId, child, ct));
        }

        return height;
    }
}

public sealed class FolderService(NoteValutDbContext db, RequestGuard validation) : IFolderService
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
        validation.Check(request);
        var name = PlannerRules.RequireFolderName(request.Name);

        if (request.ParentId is { } parentId)
        {
            if (!await db.Folders.AnyAsync(f => f.UserId == userId && f.Id == parentId, ct))
            {
                throw new ValidationException("That parent folder does not exist.");
            }

            await EnsureFolderDepthAsync(userId, parentId, ct);
        }

        var taken = await db.Folders.AnyAsync(
            f => f.UserId == userId && f.ParentId == request.ParentId && f.Name.ToLower() == name.ToLower(),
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

    public async Task<FolderDto?> MoveAsync(string userId, Guid id, Guid? parentId, CancellationToken ct = default)
    {
        var folder = await db.Folders.FirstOrDefaultAsync(f => f.UserId == userId && f.Id == id, ct);
        if (folder is null)
        {
            return null;
        }

        if (parentId == id)
        {
            throw new ValidationException("A folder cannot sit inside itself.");
        }

        if (folder.ParentId == parentId)
        {
            return new FolderDto(folder.Id, folder.Name, folder.ParentId, folder.Kind);
        }

        if (parentId is { } parent)
        {
            if (!await db.Folders.AnyAsync(f => f.UserId == userId && f.Id == parent, ct))
            {
                throw new ValidationException("That parent folder does not exist.");
            }

            if (await IsFolderDescendantAsync(userId, parent, id, ct))
            {
                throw new ValidationException("A folder cannot sit inside one of its own folders.");
            }

            await EnsureFolderMoveFitsAsync(userId, id, parent, ct);
        }
        else
        {
            var height = await FolderHeightAsync(userId, id, ct);
            if (height > PlannerRules.NestingMax)
            {
                throw new ValidationException("Folders can sit at most 8 levels deep.");
            }
        }

        var taken = await db.Folders.AnyAsync(
            f => f.UserId == userId && f.Id != id && f.ParentId == parentId && f.Name.ToLower() == folder.Name.ToLower(),
            ct);
        if (taken)
        {
            throw new ValidationException("A folder with that name already exists.");
        }

        folder.ParentId = parentId;
        folder.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return new FolderDto(folder.Id, folder.Name, folder.ParentId, folder.Kind);
    }

    private async Task EnsureFolderMoveFitsAsync(string userId, Guid movingId, Guid parentId, CancellationToken ct)
    {
        var parentDepth = 0;
        var current = parentId;
        var seen = new HashSet<Guid>();
        while (seen.Add(current))
        {
            parentDepth++;
            var parent = await db.Folders.AsNoTracking()
                .Where(f => f.UserId == userId && f.Id == current)
                .Select(f => f.ParentId)
                .FirstOrDefaultAsync(ct);
            if (parent is null)
            {
                break;
            }

            current = parent.Value;
        }

        var height = await FolderHeightAsync(userId, movingId, ct);
        if (parentDepth + height > PlannerRules.NestingMax)
        {
            throw new ValidationException("Folders can sit at most 8 levels deep.");
        }
    }

    private async Task<int> FolderHeightAsync(string userId, Guid id, CancellationToken ct)
    {
        var children = await db.Folders.AsNoTracking()
            .Where(f => f.UserId == userId && f.ParentId == id)
            .Select(f => f.Id)
            .ToListAsync(ct);
        var height = 1;
        foreach (var child in children)
        {
            height = Math.Max(height, 1 + await FolderHeightAsync(userId, child, ct));
        }

        return height;
    }

    private async Task<bool> IsFolderDescendantAsync(string userId, Guid candidateId, Guid ancestorId, CancellationToken ct)
    {
        var current = candidateId;
        var seen = new HashSet<Guid>();
        while (seen.Add(current))
        {
            if (current == ancestorId)
            {
                return true;
            }

            var parent = await db.Folders.AsNoTracking()
                .Where(f => f.UserId == userId && f.Id == current)
                .Select(f => f.ParentId)
                .FirstOrDefaultAsync(ct);
            if (parent is null)
            {
                return false;
            }

            current = parent.Value;
        }

        return true;
    }

    private async Task EnsureFolderDepthAsync(string userId, Guid parentId, CancellationToken ct)
    {
        var depth = 1;
        var current = parentId;
        var seen = new HashSet<Guid>();
        while (true)
        {
            if (!seen.Add(current) || depth >= PlannerRules.NestingMax)
            {
                throw new ValidationException("Folders can sit at most 8 levels deep.");
            }

            var parent = await db.Folders.AsNoTracking()
                .Where(f => f.UserId == userId && f.Id == current)
                .Select(f => f.ParentId)
                .FirstOrDefaultAsync(ct);
            if (parent is null)
            {
                return;
            }

            current = parent.Value;
            depth++;
        }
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

public sealed class SearchService(NoteValutDbContext db, RequestGuard validation) : ISearchService
{
    public async Task<IReadOnlyList<SearchHitDto>> SearchAsync(string userId, SearchQuery query, CancellationToken ct = default)
    {
        validation.Check(query);
        var term = PlannerRules.NormalizeSearch(query.Term) ?? "";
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

        var templates = await db.NoteTemplates.AsNoTracking()
            .Where(t => t.UserId == userId)
            .ToListAsync(ct);
        var templateHits = TemplateCatalog.All(query.Language)
            .Select(TemplateCatalog.ToListItem)
            .Concat(templates.Select(t => new TemplateListItemDto(
                t.Id, t.Title, t.Summary, t.Category, NoteHtml.Preview(t.Content), false, null, t.UpdatedAt)))
            .Where(t =>
                t.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                || (t.Summary?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false))
            .OrderBy(t => t.Title)
            .Take(limit)
            .Select(t => new SearchHitDto("template", t.Id, t.Title, t.BuiltIn ? t.Key : t.Summary))
            .ToList();

        return tasks.Concat(events).Concat(notes).Concat(diagramHits).Concat(templateHits).Take(limit).ToList();
    }

    public async Task<IReadOnlyList<SearchCatalogItemDto>> CatalogAsync(string userId, string? language = null, CancellationToken ct = default)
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

        var customTemplates = await db.NoteTemplates.AsNoTracking()
            .Where(t => t.UserId == userId)
            .ToListAsync(ct);
        var templateItems = TemplateCatalog.All(language)
            .Select(p => new SearchCatalogItemDto("template", p.Id, p.Title, p.Summary, p.Content))
            .Concat(customTemplates.Select(t => new SearchCatalogItemDto("template", t.Id, t.Title, t.Summary, NoteHtml.PlainText(t.Content))));

        return tasks.Concat(events).Concat(noteItems).Concat(diagramItems).Concat(templateItems).ToList();
    }
}

public sealed class CaptureService(ITaskService tasks, IEventService events, INoteService notes, RequestGuard validation) : ICaptureService
{
    public async Task<SearchHitDto> CaptureAsync(string userId, CaptureRequest request, CancellationToken ct = default)
    {
        validation.Check(request);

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
