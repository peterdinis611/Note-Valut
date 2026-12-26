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

public sealed class NoteService(
    NoteValutDbContext db,
    RequestGuard validation,
    Microsoft.AspNetCore.Identity.UserManager<NoteValut.Infrastructure.Identity.ApplicationUser> users,
    IInboxService inbox) : INoteService
{
    public async Task<IReadOnlyList<NoteListItemDto>> ListAsync(string userId, NoteQuery query, CancellationToken ct = default)
    {
        validation.Check(query);
        var limit = Math.Clamp(query.Limit, 1, 80);
        var notes = await LoadListedPageAsync(userId, query, 1, limit, ct);
        return notes.Items;
    }

    public async Task<PagedResult<NoteListItemDto>> ListPagedAsync(string userId, NoteQuery query, CancellationToken ct = default)
    {
        var size = Math.Clamp(query.PageSize, 1, 80);
        return await LoadListedPageAsync(userId, query, query.Page, size, ct);
    }

    public async Task<NoteDto?> GetAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var note = await db.Notes
            .AsNoTracking()
            .Include(n => n.Blocks)
            .FirstOrDefaultAsync(n => n.UserId == userId && n.Id == id, ct);
        if (note is null)
        {
            return null;
        }

        note.Content = await ExpandSyncedAsync(userId, note.Content, ct);
        return Map(note);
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
        if (note.LockedAt is not null)
        {
            throw new ValidationException("Unlock this page before editing it.");
        }

        var title = PlannerRules.NoteTitle(request.Title);
        var content = PlannerRules.ValidateContent(request.Content);
        await EnsureFolderAsync(userId, request.FolderId, ct);

        var previousTitle = note.Title;
        var previousContent = note.Content;
        note.Title = title;
        note.FolderId = request.FolderId;
        note.UpdatedAt = DateTimeOffset.UtcNow;

        var incomingBlocks = request.Blocks is null || request.Blocks.Count == 0
            ? [new SaveNoteBlockRequest(null, NoteBlockKind.Paragraph, string.Empty, false, 0)]
            : request.Blocks.OrderBy(b => b.SortOrder).ToList();

        var cleaned = content is null
            ? NoteHtml.FromBlocks(incomingBlocks.Select(b => new NoteBlock
            {
                Kind = b.Kind,
                Text = b.Text ?? "",
                IsChecked = b.IsChecked,
                SortOrder = b.SortOrder
            }))
            : NoteHtmlSanitizer.Clean(content);
        var rewritten = await RewriteWikiAsync(userId, note.Id, cleaned, ct);
        note.Content = rewritten.Html;
        await RememberSyncedAsync(userId, note.Content, ct);
        await RememberRevisionAsync(note, previousTitle, previousContent, ct);
        await SyncLinksAsync(userId, note.Id, rewritten.Hits, ct);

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
        await inbox.NotifyMentionsAsync(userId, userId, ContentKinds.Note, note.Id, note.Title, $"/notes/{note.Id}", NoteHtml.PlainText(note.Content), ct);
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

    public async Task<NoteDto?> SetPinnedAsync(string userId, Guid id, bool pinned, CancellationToken ct = default)
    {
        var note = await db.Notes.Include(n => n.Blocks).FirstOrDefaultAsync(n => n.UserId == userId && n.Id == id, ct);
        if (note is null)
        {
            return null;
        }

        note.PinnedAt = pinned ? DateTimeOffset.UtcNow : null;
        note.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(note);
    }

    public async Task<IReadOnlyList<NoteListItemDto>> ListPinnedAsync(string userId, CancellationToken ct = default)
    {
        var notes = await db.Notes.AsNoTracking()
            .Include(n => n.Folder)
            .Where(n => n.UserId == userId && n.PinnedAt != null)
            .ToListAsync(ct);
        var ordered = notes.OrderByDescending(n => n.PinnedAt).ToList();
        return await MapListedAsync(userId, ordered, ct);
    }

    public async Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var note = await db.Notes.FirstOrDefaultAsync(n => n.UserId == userId && n.Id == id, ct);
        if (note is null)
        {
            return false;
        }

        var now = DateTimeOffset.UtcNow;
        var doomed = await CollectTreeAsync(userId, id, ct);
        foreach (var item in doomed)
        {
            item.DeletedAt = now;
            item.PinnedAt = null;
            item.UpdatedAt = now;
        }

        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<NoteLookupDto>> LookupAsync(string userId, string? query, CancellationToken ct = default)
    {
        var term = query?.Trim() ?? "";
        var notes = db.Notes.AsNoTracking().Where(note => note.UserId == userId);
        if (term.Length > 0)
        {
            notes = notes.Where(note => EF.Functions.Like(note.Title, "%" + term + "%"));
        }

        var found = await notes
            .Select(note => new { note.Id, note.Title, note.Icon, note.UpdatedAt })
            .ToListAsync(ct);
        return found
            .OrderByDescending(note => note.UpdatedAt)
            .Take(8)
            .Select(note => new NoteLookupDto(note.Id, note.Title, note.Icon))
            .ToList();
    }

    public async Task<IReadOnlyList<NoteBacklinkDto>> BacklinksAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var exists = await db.Notes.AsNoTracking().AnyAsync(note => note.UserId == userId && note.Id == id, ct);
        if (!exists)
        {
            return [];
        }

        return await db.NoteLinks.AsNoTracking()
            .Where(link => link.UserId == userId && link.TargetId == id)
            .OrderBy(link => link.Source!.Title)
            .Select(link => new NoteBacklinkDto(link.SourceId, link.Source!.Title, link.Source.Icon))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<NoteRevisionDto>> ListRevisionsAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var exists = await db.Notes.AsNoTracking().AnyAsync(note => note.UserId == userId && note.Id == id, ct);
        if (!exists)
        {
            return [];
        }

        var revisions = (await db.NoteRevisions.AsNoTracking()
            .Where(revision => revision.UserId == userId && revision.NoteId == id)
            .ToListAsync(ct))
            .OrderByDescending(revision => revision.CreatedAt)
            .Take(PlannerRules.NoteRevisionMax)
            .ToList();
        return revisions
            .Select(revision => new NoteRevisionDto(revision.Id, revision.Title, revision.CreatedAt, NoteHtml.Preview(revision.Content) ?? ""))
            .ToList();
    }

    public async Task<NoteRevisionDetailDto?> GetRevisionAsync(string userId, Guid id, Guid revisionId, CancellationToken ct = default)
    {
        var revision = await db.NoteRevisions.AsNoTracking()
            .FirstOrDefaultAsync(item => item.UserId == userId && item.NoteId == id && item.Id == revisionId, ct);
        return revision is null
            ? null
            : new NoteRevisionDetailDto(revision.Id, revision.Title, revision.Content, revision.CreatedAt);
    }

    public async Task<NoteDto?> RestoreRevisionAsync(string userId, Guid id, Guid revisionId, CancellationToken ct = default)
    {
        var note = await db.Notes.Include(n => n.Blocks).FirstOrDefaultAsync(n => n.UserId == userId && n.Id == id, ct);
        if (note is null)
        {
            return null;
        }

        var revision = await db.NoteRevisions.FirstOrDefaultAsync(item => item.UserId == userId && item.NoteId == id && item.Id == revisionId, ct);
        if (revision is null)
        {
            return null;
        }

        if (note.LockedAt is not null)
        {
            throw new ValidationException("Unlock this page before editing it.");
        }

        await RememberRevisionAsync(note, note.Title, note.Content, ct, force: true);
        note.Title = PlannerRules.NoteTitle(revision.Title);
        var rewritten = await RewriteWikiAsync(userId, note.Id, NoteHtmlSanitizer.Clean(revision.Content), ct);
        note.Content = rewritten.Html;
        note.UpdatedAt = DateTimeOffset.UtcNow;
        await SyncLinksAsync(userId, note.Id, rewritten.Hits, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<NoteDto?> SetAppearanceAsync(string userId, Guid id, SaveNoteAppearanceRequest request, CancellationToken ct = default)
    {
        var note = await db.Notes.Include(n => n.Blocks).FirstOrDefaultAsync(n => n.UserId == userId && n.Id == id, ct);
        if (note is null)
        {
            return null;
        }

        var icon = DatabaseRules.NormalizeIcon(request.Icon);
        var cover = DatabaseRules.NormalizeCover(request.Cover);
        if (NoteAppearance.CoverFileId(cover) is Guid coverFile)
        {
            var image = await db.NoteFiles.AnyAsync(
                file => file.UserId == userId && file.NoteId == note.Id && file.Id == coverFile && file.Kind == "image",
                ct);
            if (!image)
            {
                throw new ValidationException("Choose an image from this page for the cover.");
            }
        }

        note.Icon = icon;
        note.Cover = cover;
        note.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(note);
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

        var now = DateTimeOffset.UtcNow;
        foreach (var note in notes)
        {
            note.ParentId = null;
            note.DeletedAt = now;
            note.PinnedAt = null;
            note.UpdatedAt = now;
        }

        await db.SaveChangesAsync(ct);
        return notes.Count;
    }

    private async Task<List<Note>> CollectTreeAsync(string userId, Guid rootId, CancellationToken ct)
    {
        var found = new List<Note>();
        var frontier = new List<Guid> { rootId };
        var seen = new HashSet<Guid>();
        while (frontier.Count > 0)
        {
            var batch = await db.Notes.Where(n => n.UserId == userId && frontier.Contains(n.Id)).ToListAsync(ct);
            var children = await db.Notes.Where(n => n.UserId == userId && n.ParentId != null && frontier.Contains(n.ParentId.Value)).ToListAsync(ct);
            frontier = [];
            foreach (var note in batch.Concat(children))
            {
                if (!seen.Add(note.Id))
                {
                    continue;
                }

                found.Add(note);
                frontier.Add(note.Id);
            }
        }

        return found;
    }

    private async Task<PagedResult<NoteListItemDto>> LoadListedPageAsync(
        string userId,
        NoteQuery query,
        int requestedPage,
        int size,
        CancellationToken ct)
    {
        validation.Check(query);
        var filtered = ListedQuery(userId, query);
        var keys = await filtered.Select(n => new { n.Id, n.UpdatedAt }).ToListAsync(ct);
        var ordered = keys.OrderByDescending(n => n.UpdatedAt).ToList();
        var total = ordered.Count;
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)size));
        var page = Math.Clamp(requestedPage, 1, pages);
        var ids = ordered.Skip((page - 1) * size).Take(size).Select(n => n.Id).ToList();
        var notes = ids.Count == 0
            ? []
            : await db.Notes.AsNoTracking().Include(n => n.Folder).Where(n => ids.Contains(n.Id)).ToListAsync(ct);
        var byId = notes.ToDictionary(n => n.Id);
        var listed = ids.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
        if (query.IncludeDescendants && listed.Count > 0)
        {
            listed.AddRange(await LoadDescendantsAsync(userId, listed.Select(n => n.Id).ToList(), ct));
        }

        return new PagedResult<NoteListItemDto>
        {
            Items = await MapListedAsync(userId, listed, ct),
            Page = page,
            PageSize = size,
            TotalCount = total
        };
    }

    private async Task<List<Note>> LoadDescendantsAsync(string userId, List<Guid> rootIds, CancellationToken ct)
    {
        var found = new List<Note>();
        var seen = rootIds.ToHashSet();
        var frontier = rootIds;
        while (frontier.Count > 0)
        {
            var children = await db.Notes.AsNoTracking()
                .Include(n => n.Folder)
                .Where(n => n.UserId == userId && n.ParentId != null && frontier.Contains(n.ParentId.Value))
                .ToListAsync(ct);
            frontier = [];
            foreach (var child in children)
            {
                if (!seen.Add(child.Id))
                {
                    continue;
                }

                found.Add(child);
                frontier.Add(child.Id);
            }
        }

        return found;
    }

    private async Task<List<NoteListItemDto>> MapListedAsync(string userId, IReadOnlyList<Note> notes, CancellationToken ct)
    {
        var parentIds = notes.Where(n => n.ParentId is not null).Select(n => n.ParentId!.Value).Distinct().ToList();
        var titles = parentIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Notes.AsNoTracking()
                .Where(n => n.UserId == userId && parentIds.Contains(n.Id))
                .ToDictionaryAsync(n => n.Id, n => n.Title, ct);
        return notes.Select(n => ToListItem(n, n.ParentId is { } parentId && titles.TryGetValue(parentId, out var title) ? title : null)).ToList();
    }

    private IQueryable<Note> ListedQuery(string userId, NoteQuery query)
    {
        var q = db.Notes.AsNoTracking().Where(n => n.UserId == userId);

        if (query.PinnedOnly)
        {
            q = q.Where(n => n.PinnedAt != null);
        }
        else if (query.ExcludePinned)
        {
            q = q.Where(n => n.PinnedAt == null);
        }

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

        var term = PlannerRules.NormalizeSearch(query.Search);
        if (term is not null)
        {
            var like = SearchIndex.LikePattern(term);
            q = q.Where(n => EF.Functions.Like(n.SearchText, like, "\\"));
        }

        return q;
    }

    private static NoteListItemDto ToListItem(Note n, string? parentTitle = null) => new(
        n.Id,
        n.Title,
        n.FolderId,
        n.UpdatedAt,
        NoteHtml.Preview(n.Content),
        n.Folder?.Name,
        n.ParentId,
        parentTitle,
        n.PinnedAt is not null,
        n.Icon,
        n.Cover);

    private async Task<List<Note>> MatchAsync(string userId, NoteQuery query, CancellationToken ct)
    {
        validation.Check(query);
        var ids = await ListedQuery(userId, query).Select(n => n.Id).ToListAsync(ct);
        return ids.Count == 0
            ? []
            : await db.Notes.Where(n => ids.Contains(n.Id)).ToListAsync(ct);
    }

    internal static NoteDto Map(Note note) => new(
        note.Id,
        note.Title,
        note.FolderId,
        note.UpdatedAt,
        note.Blocks.OrderBy(b => b.SortOrder).Select(b => new NoteBlockDto(b.Id, b.Kind, b.Text, b.IsChecked, b.SortOrder)).ToList(),
        NoteHtml.Resolve(note.Content, note.Blocks),
        note.ParentId,
        note.PinnedAt is not null,
        note.Icon,
        note.Cover,
        note.LockedAt is not null,
        note.DailyOn);

    private async Task<(string Html, IReadOnlyList<WikiHit> Hits)> RewriteWikiAsync(string userId, Guid noteId, string html, CancellationToken ct)
    {
        var pages = (await db.Notes.AsNoTracking()
            .Where(note => note.UserId == userId)
            .Select(note => new { note.Id, note.Title, note.UpdatedAt })
            .ToListAsync(ct))
            .OrderByDescending(note => note.UpdatedAt)
            .ToList();
        var map = new Dictionary<string, (Guid Id, string Title)>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in pages)
        {
            map.TryAdd(page.Title, (page.Id, page.Title));
        }

        return NoteWiki.Rewrite(html, noteId, map);
    }

    private async Task RememberRevisionAsync(Note note, string title, string content, CancellationToken ct, bool force = false)
    {
        if (!force && string.Equals(note.Title, title, StringComparison.Ordinal) && string.Equals(note.Content, content, StringComparison.Ordinal))
        {
            return;
        }

        var latest = (await db.NoteRevisions
            .Where(revision => revision.NoteId == note.Id)
            .ToListAsync(ct))
            .OrderByDescending(revision => revision.CreatedAt)
            .FirstOrDefault();
        if (latest is not null &&
            string.Equals(latest.Title, title, StringComparison.Ordinal) &&
            string.Equals(latest.Content, content, StringComparison.Ordinal))
        {
            return;
        }

        db.NoteRevisions.Add(new NoteRevision
        {
            UserId = note.UserId,
            NoteId = note.Id,
            Title = title,
            Content = content
        });

        var extra = (await db.NoteRevisions
            .Where(revision => revision.NoteId == note.Id)
            .ToListAsync(ct))
            .OrderByDescending(revision => revision.CreatedAt)
            .Skip(PlannerRules.NoteRevisionMax - 1)
            .ToList();
        if (extra.Count > 0)
        {
            db.NoteRevisions.RemoveRange(extra);
        }
    }

    private async Task SyncLinksAsync(string userId, Guid noteId, IReadOnlyList<WikiHit> hits, CancellationToken ct)
    {
        var existing = await db.NoteLinks.Where(link => link.SourceId == noteId).ToListAsync(ct);
        db.NoteLinks.RemoveRange(existing);
        foreach (var hit in hits)
        {
            db.NoteLinks.Add(new NoteLink
            {
                UserId = userId,
                SourceId = noteId,
                TargetId = hit.TargetId,
                Label = hit.Label
            });
        }
    }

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

    public async Task<NoteDto?> SetLockedAsync(string userId, Guid id, bool locked, CancellationToken ct = default)
    {
        var note = await db.Notes.Include(n => n.Blocks).FirstOrDefaultAsync(n => n.UserId == userId && n.Id == id, ct);
        if (note is null)
        {
            return null;
        }

        note.LockedAt = locked ? DateTimeOffset.UtcNow : null;
        note.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        note.Content = await ExpandSyncedAsync(userId, note.Content, ct);
        return Map(note);
    }

    public async Task<IReadOnlyList<NoteDto>> ImportMarkdownAsync(string userId, IReadOnlyList<(string FileName, string Markdown)> files, CancellationToken ct = default)
    {
        if (files.Count == 0)
        {
            throw new ValidationException("Choose a Markdown file.");
        }

        if (files.Count > 80)
        {
            throw new ValidationException("Import at most 80 Markdown files at once.");
        }

        var created = new List<NoteDto>();
        foreach (var file in files)
        {
            var markdown = file.Markdown ?? "";
            if (markdown.Length > PlannerRules.NoteContentMax)
            {
                throw new ValidationException("A Markdown file is too large.");
            }

            var note = await CreateAsync(userId, new CreateNoteRequest(
                NoteMarkdown.TitleFrom(file.FileName, markdown),
                null,
                null,
                NoteMarkdown.ToHtml(markdown)), ct);
            var rewritten = await SaveAsync(userId, note.Id, new SaveNoteRequest(note.Title, note.FolderId, [], note.Content), ct);
            created.Add(rewritten ?? note);
        }

        return created;
    }

    public async Task<IReadOnlyList<NoteCommentDto>> ListCommentsAsync(string userId, Guid noteId, CancellationToken ct = default)
    {
        if (!await db.Notes.AnyAsync(note => note.UserId == userId && note.Id == noteId, ct))
        {
            return [];
        }

        var comments = await db.NoteComments.AsNoTracking()
            .Where(comment => comment.NoteId == noteId)
            .ToListAsync(ct);
        return comments
            .OrderBy(comment => comment.CreatedAt)
            .Select(MapComment)
            .ToList();
    }

    public Task<NoteCommentDto> SaveCommentAsync(string userId, Guid noteId, SaveNoteCommentRequest request, CancellationToken ct = default) =>
        SaveCommentAsync(userId, noteId, request, userId, ct);

    public async Task<NoteCommentDto> SaveCommentAsync(string userId, Guid noteId, SaveNoteCommentRequest request, string actorId, CancellationToken ct = default)
    {
        var note = await db.Notes.FirstOrDefaultAsync(item => item.UserId == userId && item.Id == noteId, ct)
            ?? throw new ValidationException("That page is gone.");

        if (request.Resolve && request.Id is Guid resolveId)
        {
            var existing = await db.NoteComments.FirstOrDefaultAsync(item => item.NoteId == noteId && item.Id == resolveId, ct)
                ?? throw new ValidationException("That comment is gone.");
            existing.ResolvedAt = existing.ResolvedAt is null ? DateTimeOffset.UtcNow : null;
            existing.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return MapComment(existing);
        }

        var blockId = (request.BlockId ?? "").Trim();
        var body = (request.Body ?? "").Trim();
        if (blockId.Length is 0 or > 40 || !blockId.All(ch => char.IsLetterOrDigit(ch) || ch is '-'))
        {
            throw new ValidationException("That block is not valid.");
        }

        if (body.Length == 0)
        {
            throw new ValidationException("Write a comment.");
        }

        if (body.Length > PlannerRules.NoteCommentMax)
        {
            throw new ValidationException($"A comment can be at most {PlannerRules.NoteCommentMax} characters.");
        }

        NoteComment comment;
        if (request.Id is Guid commentId)
        {
            comment = await db.NoteComments.FirstOrDefaultAsync(item => item.NoteId == noteId && item.Id == commentId, ct)
                ?? throw new ValidationException("That comment is gone.");
            if (comment.AuthorId != actorId && comment.UserId != actorId)
            {
                throw new ValidationException("You can edit only your own comment.");
            }

            comment.Body = body;
            comment.UpdatedAt = DateTimeOffset.UtcNow;
        }
        else
        {
            var actor = await users.FindByIdAsync(actorId);
            comment = new NoteComment
            {
                UserId = userId,
                NoteId = noteId,
                ParentId = request.ParentId,
                AuthorId = actorId,
                AuthorName = string.IsNullOrWhiteSpace(actor?.DisplayName) ? actor?.Email ?? "" : actor.DisplayName,
                BlockId = blockId,
                Body = body
            };
            db.NoteComments.Add(comment);
        }

        await db.SaveChangesAsync(ct);
        await inbox.NotifyCommentAsync(actorId, userId, note.Title, $"/notes/{note.Id}", body, ct);
        await inbox.NotifyMentionsAsync(actorId, userId, ContentKinds.Note, note.Id, note.Title, $"/notes/{note.Id}", body, ct);
        return MapComment(comment);
    }

    public Task<bool> DeleteCommentAsync(string userId, Guid noteId, Guid commentId, CancellationToken ct = default) =>
        DeleteCommentAsync(userId, noteId, commentId, userId, ct);

    public async Task<bool> DeleteCommentAsync(string userId, Guid noteId, Guid commentId, string actorId, CancellationToken ct = default)
    {
        var note = await db.Notes.AsNoTracking().FirstOrDefaultAsync(item => item.UserId == userId && item.Id == noteId, ct);
        if (note is null)
        {
            return false;
        }

        var comment = await db.NoteComments.FirstOrDefaultAsync(
            item => item.NoteId == noteId && item.Id == commentId, ct);
        if (comment is null)
        {
            return false;
        }

        if (comment.AuthorId != actorId && comment.UserId != actorId && userId != actorId)
        {
            throw new ValidationException("You can remove only your own comment.");
        }

        var replies = await db.NoteComments.Where(item => item.ParentId == comment.Id).ToListAsync(ct);
        db.NoteComments.RemoveRange(replies);
        db.NoteComments.Remove(comment);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static NoteCommentDto MapComment(NoteComment comment) =>
        new(comment.Id, comment.BlockId, comment.Body, comment.UpdatedAt, comment.ParentId, comment.AuthorName, comment.ResolvedAt);

    public async Task<SyncedBlockDto> CreateSyncedBlockAsync(string userId, string? content, CancellationToken ct = default)
    {
        var count = await db.SyncedBlocks.CountAsync(block => block.UserId == userId, ct);
        if (count >= PlannerRules.SyncedBlockMax)
        {
            throw new ValidationException($"You can keep at most {PlannerRules.SyncedBlockMax} synced blocks.");
        }

        var block = new SyncedBlock
        {
            UserId = userId,
            Content = NoteHtmlSanitizer.Clean(content)
        };
        db.SyncedBlocks.Add(block);
        await db.SaveChangesAsync(ct);
        return new SyncedBlockDto(block.Id, block.Content, block.UpdatedAt);
    }

    public async Task<SyncedBlockDto?> GetSyncedBlockAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var block = await db.SyncedBlocks.AsNoTracking().FirstOrDefaultAsync(item => item.UserId == userId && item.Id == id, ct);
        return block is null ? null : new SyncedBlockDto(block.Id, block.Content, block.UpdatedAt);
    }

    public async Task<NoteGraphDto> GraphAsync(string userId, Guid? aroundId = null, int depth = 2, CancellationToken ct = default)
    {
        var notes = await db.Notes.AsNoTracking()
            .Where(note => note.UserId == userId)
            .Select(note => new { note.Id, note.Title, note.Icon })
            .ToListAsync(ct);
        var links = await db.NoteLinks.AsNoTracking()
            .Where(link => link.UserId == userId)
            .Select(link => new { link.SourceId, link.TargetId })
            .ToListAsync(ct);

        HashSet<Guid>? keep = null;
        if (aroundId is { } focus)
        {
            if (notes.All(note => note.Id != focus))
            {
                return new NoteGraphDto([], [], focus);
            }

            keep = [focus];
            var frontier = new HashSet<Guid> { focus };
            var hops = Math.Clamp(depth, 1, 3);
            for (var hop = 0; hop < hops; hop++)
            {
                var next = new HashSet<Guid>();
                foreach (var link in links)
                {
                    if (frontier.Contains(link.SourceId) && keep.Add(link.TargetId))
                    {
                        next.Add(link.TargetId);
                    }

                    if (frontier.Contains(link.TargetId) && keep.Add(link.SourceId))
                    {
                        next.Add(link.SourceId);
                    }
                }

                frontier = next;
                if (frontier.Count == 0)
                {
                    break;
                }
            }
        }

        var visible = notes.Where(note => keep is null || keep.Contains(note.Id)).Take(400).ToList();
        var ids = visible.Select(note => note.Id).ToHashSet();
        var edges = links
            .Where(link => ids.Contains(link.SourceId) && ids.Contains(link.TargetId))
            .Select(link => new NoteGraphEdgeDto(link.SourceId, link.TargetId))
            .ToList();
        var degree = visible.ToDictionary(note => note.Id, _ => 0);
        foreach (var edge in edges)
        {
            degree[edge.SourceId]++;
            degree[edge.TargetId]++;
        }

        var nodes = visible
            .Select(note => new NoteGraphNodeDto(note.Id, note.Title, note.Icon, degree[note.Id]))
            .OrderByDescending(note => note.Degree)
            .ThenBy(note => note.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        return new NoteGraphDto(nodes, edges, aroundId);
    }

    public async Task<NoteGraphDto?> AddGraphLinkAsync(string userId, Guid sourceId, Guid targetId, Guid? aroundId = null, int depth = 2, CancellationToken ct = default)
    {
        if (sourceId == targetId)
        {
            throw new ValidationException("A page cannot link to itself.");
        }

        var source = await db.Notes.AsNoTracking().FirstOrDefaultAsync(note => note.UserId == userId && note.Id == sourceId, ct);
        var target = await db.Notes.AsNoTracking().FirstOrDefaultAsync(note => note.UserId == userId && note.Id == targetId, ct);
        if (source is null || target is null)
        {
            return null;
        }

        var linked = await db.NoteLinks.AsNoTracking().AnyAsync(link => link.SourceId == sourceId && link.TargetId == targetId, ct);
        if (!linked)
        {
            var saved = await SaveAsync(userId, sourceId, new SaveNoteRequest(source.Title, source.FolderId, [], NoteWiki.AppendLink(source.Content, target.Id, target.Title)), ct);
            if (saved is null)
            {
                return null;
            }
        }

        return await GraphAsync(userId, aroundId, depth, ct);
    }

    public async Task<NoteGraphDto?> RemoveGraphLinkAsync(string userId, Guid sourceId, Guid targetId, Guid? aroundId = null, int depth = 2, CancellationToken ct = default)
    {
        var source = await db.Notes.AsNoTracking().FirstOrDefaultAsync(note => note.UserId == userId && note.Id == sourceId, ct);
        var target = await db.Notes.AsNoTracking().FirstOrDefaultAsync(note => note.UserId == userId && note.Id == targetId, ct);
        if (source is null || target is null)
        {
            return null;
        }

        var titleOwner = (await db.Notes.AsNoTracking()
            .Where(note => note.UserId == userId)
            .Select(note => new { note.Id, note.Title, note.UpdatedAt })
            .ToListAsync(ct))
            .Where(note => string.Equals(note.Title, target.Title, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(note => note.UpdatedAt)
            .Select(note => note.Id)
            .FirstOrDefault();
        var next = NoteWiki.RemoveLink(source.Content, target.Id, target.Title, titleOwner == target.Id);
        if (!string.Equals(next, source.Content, StringComparison.Ordinal))
        {
            var saved = await SaveAsync(userId, sourceId, new SaveNoteRequest(source.Title, source.FolderId, [], next), ct);
            if (saved is null)
            {
                return null;
            }
        }

        return await GraphAsync(userId, aroundId, depth, ct);
    }

    public async Task<IReadOnlyList<NoteBacklinkDto>> OutgoingAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var exists = await db.Notes.AsNoTracking().AnyAsync(note => note.UserId == userId && note.Id == id, ct);
        if (!exists)
        {
            return [];
        }

        return await db.NoteLinks.AsNoTracking()
            .Where(link => link.UserId == userId && link.SourceId == id)
            .OrderBy(link => link.Target!.Title)
            .Select(link => new NoteBacklinkDto(link.TargetId, link.Target!.Title, link.Target.Icon))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<NoteMentionDto>> UnlinkedMentionsAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var note = await db.Notes.AsNoTracking().FirstOrDefaultAsync(item => item.UserId == userId && item.Id == id, ct);
        if (note is null || note.Title.Trim().Length < 3)
        {
            return [];
        }

        var title = note.Title.Trim();
        var linked = await db.NoteLinks.AsNoTracking()
            .Where(link => link.UserId == userId && link.TargetId == id)
            .Select(link => link.SourceId)
            .ToListAsync(ct);
        var skip = linked.ToHashSet();
        skip.Add(id);
        var like = SearchIndex.LikePattern(title);
        var candidates = await db.Notes.AsNoTracking()
            .Where(item => item.UserId == userId && !skip.Contains(item.Id) && EF.Functions.Like(item.SearchText, like, "\\"))
            .Select(item => new { item.Id, item.Title, item.Icon, item.SearchText })
            .Take(24)
            .ToListAsync(ct);

        return candidates
            .Select(item => new NoteMentionDto(item.Id, item.Title, item.Icon, Snippet(item.SearchText, title)))
            .ToList();
    }

    public async Task<NotePreviewDto?> PreviewAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var note = await db.Notes.AsNoTracking().FirstOrDefaultAsync(item => item.UserId == userId && item.Id == id, ct);
        return note is null ? null : new NotePreviewDto(note.Id, note.Title, note.Icon, NoteHtml.Preview(note.Content, max: 220));
    }

    public async Task<NoteDto> OpenDailyAsync(string userId, DateOnly date, string? language = null, CancellationToken ct = default)
    {
        var existing = await db.Notes.IgnoreQueryFilters()
            .FirstOrDefaultAsync(note => note.UserId == userId && note.DailyOn == date, ct);
        if (existing is not null)
        {
            if (existing.DeletedAt is not null)
            {
                existing.DeletedAt = null;
                existing.UpdatedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(ct);
            }

            return (await GetAsync(userId, existing.Id, ct))!;
        }

        var culture = string.Equals(language, "sk", StringComparison.OrdinalIgnoreCase)
            ? new System.Globalization.CultureInfo("sk-SK")
            : new System.Globalization.CultureInfo("en-GB");
        var title = date.ToDateTime(TimeOnly.MinValue).ToString("dddd, d MMMM yyyy", culture);
        var note = new Note
        {
            UserId = userId,
            Title = PlannerRules.NoteTitle(title),
            DailyOn = date,
            Content = "<p></p>"
        };
        note.Blocks.Add(new NoteBlock
        {
            Note = note,
            Kind = NoteBlockKind.Paragraph,
            Text = "",
            SortOrder = 0
        });
        db.Notes.Add(note);
        await db.SaveChangesAsync(ct);
        return Map(note);
    }

    public async Task<IReadOnlyList<NoteMarkdownFileDto>> ExportMarkdownAsync(string userId, Guid? id = null, CancellationToken ct = default)
    {
        var query = db.Notes.AsNoTracking().Where(note => note.UserId == userId);
        if (id is { } noteId)
        {
            query = query.Where(note => note.Id == noteId);
        }

        var notes = await query.OrderBy(note => note.Title).ToListAsync(ct);
        return notes
            .Select(note => new NoteMarkdownFileDto(
                NoteMarkdown.SafeFileName(note.Title, note.Id),
                NoteMarkdown.ToMarkdown(note.Title, note.Content)))
            .ToList();
    }

    private static string Snippet(string text, string title)
    {
        var index = text.IndexOf(title, StringComparison.CurrentCultureIgnoreCase);
        if (index < 0)
        {
            return text.Length <= 140 ? text : text[..140] + "…";
        }

        var start = Math.Max(0, index - 40);
        var length = Math.Min(text.Length - start, title.Length + 80);
        var slice = text.Substring(start, length).Trim();
        return (start > 0 ? "…" : "") + slice + (start + length < text.Length ? "…" : "");
    }

    private async Task<string> ExpandSyncedAsync(string userId, string html, CancellationToken ct)
    {
        var ids = NotePageBlocks.ReadSynced(html).Select(item => item.Id).Distinct().ToList();
        if (ids.Count == 0)
        {
            return html;
        }

        var blocks = await db.SyncedBlocks.AsNoTracking()
            .Where(block => block.UserId == userId && ids.Contains(block.Id))
            .ToDictionaryAsync(block => block.Id, block => block.Content, ct);
        return NotePageBlocks.ExpandSynced(html, blocks);
    }

    private async Task RememberSyncedAsync(string userId, string html, CancellationToken ct)
    {
        foreach (var (id, inner) in NotePageBlocks.ReadSynced(html))
        {
            var block = await db.SyncedBlocks.FirstOrDefaultAsync(item => item.UserId == userId && item.Id == id, ct);
            if (block is null)
            {
                continue;
            }

            var clean = NoteHtmlSanitizer.Clean(inner);
            if (clean.Length > 20_000)
            {
                throw new ValidationException("A synced block is too large.");
            }

            block.Content = clean;
            block.UpdatedAt = DateTimeOffset.UtcNow;
        }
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

public sealed class TagService(NoteValutDbContext db, RequestGuard validation) : ITagService
{
    public async Task<IReadOnlyList<TagDto>> ListAsync(string userId, CancellationToken ct = default)
    {
        return await db.Tags.AsNoTracking()
            .Where(t => t.UserId == userId)
            .OrderBy(t => t.Name)
            .Select(t => new TagDto(t.Id, t.Name, t.Color))
            .ToListAsync(ct);
    }

    public async Task<TagDto> CreateAsync(string userId, CreateTagRequest request, CancellationToken ct = default)
    {
        validation.Check(request);
        var name = PlannerRules.RequireTagName(request.Name);
        var taken = await db.Tags.AnyAsync(
            t => t.UserId == userId && t.Name.ToLower() == name.ToLower(),
            ct);
        if (taken)
        {
            throw new ValidationException("A tag with that name already exists.");
        }

        var used = await db.Tags.AsNoTracking()
            .Where(t => t.UserId == userId)
            .Select(t => t.Color)
            .ToListAsync(ct);
        var tag = new Tag
        {
            UserId = userId,
            Name = name,
            Color = PlannerRules.NormalizeTagColor(request.Color, used)
        };
        db.Tags.Add(tag);
        await db.SaveChangesAsync(ct);
        return new TagDto(tag.Id, tag.Name, tag.Color);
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
        var kind = (query.Kind ?? "").Trim().ToLowerInvariant();
        var filtered = query.TagId is not null || query.FolderId is not null || query.From is not null || query.To is not null || kind.Length > 0;
        if (term.Length == 0 && !filtered)
        {
            return [];
        }

        var limit = Math.Clamp(query.Limit, 1, 40);
        var like = term.Length == 0 ? "%" : SearchIndex.LikePattern(term);
        bool Want(string value) => kind.Length == 0 || kind == value;

        var taskQuery = db.Tasks.AsNoTracking().Where(t => t.UserId == userId);
        if (term.Length > 0)
        {
            taskQuery = taskQuery.Where(t => EF.Functions.Like(t.Title, like, "\\") || (t.Description != null && EF.Functions.Like(t.Description, like, "\\")));
        }
        if (query.FolderId is { } taskFolder)
        {
            taskQuery = taskQuery.Where(t => t.FolderId == taskFolder);
        }
        if (query.TagId is { } taskTag)
        {
            taskQuery = taskQuery.Where(t => t.TaskTags.Any(link => link.TagId == taskTag));
        }
        if (query.From is { } taskFrom)
        {
            taskQuery = taskQuery.Where(t => t.DueDate != null && t.DueDate >= taskFrom);
        }
        if (query.To is { } taskTo)
        {
            taskQuery = taskQuery.Where(t => t.DueDate != null && t.DueDate <= taskTo);
        }

        var tasks = Want("task")
            ? await taskQuery.OrderBy(t => t.Title).Take(limit).Select(t => new SearchHitDto("task", t.Id, t.Title, t.Status.ToString())).ToListAsync(ct)
            : [];

        var eventQuery = db.Events.AsNoTracking().Where(e => e.UserId == userId);
        if (term.Length > 0)
        {
            eventQuery = eventQuery.Where(e => EF.Functions.Like(e.Title, like, "\\") || (e.Description != null && EF.Functions.Like(e.Description, like, "\\")));
        }
        if (query.TagId is { } eventTag)
        {
            eventQuery = eventQuery.Where(e => e.EventTags.Any(link => link.TagId == eventTag));
        }

        var events = Want("event")
            ? (await eventQuery.ToListAsync(ct))
                .Where(e => query.From is null || DateOnly.FromDateTime(e.Start.UtcDateTime) >= query.From)
                .Where(e => query.To is null || DateOnly.FromDateTime(e.Start.UtcDateTime) <= query.To)
                .OrderBy(e => e.Start)
                .Take(limit)
                .Select(e => new SearchHitDto("event", e.Id, e.Title, e.Start.ToString("g")))
                .ToList()
            : [];

        var noteQuery = db.Notes.AsNoTracking().Where(n => n.UserId == userId);
        if (term.Length > 0)
        {
            noteQuery = noteQuery.Where(n => EF.Functions.Like(n.SearchText, like, "\\"));
        }
        if (query.FolderId is { } noteFolder)
        {
            noteQuery = noteQuery.Where(n => n.FolderId == noteFolder);
        }
        if (query.TagId is { } noteTag)
        {
            noteQuery = noteQuery.Where(n => n.NoteTags.Any(link => link.TagId == noteTag));
        }

        var notes = Want("note")
            ? await noteQuery.OrderBy(n => n.Title).Take(limit).Select(n => new { n.Id, n.Title, n.Content, n.ParentId, n.UpdatedAt }).ToListAsync(ct)
            : [];
        notes = notes
            .Where(n => query.From is null || DateOnly.FromDateTime(n.UpdatedAt.UtcDateTime) >= query.From)
            .Where(n => query.To is null || DateOnly.FromDateTime(n.UpdatedAt.UtcDateTime) <= query.To)
            .ToList();
        var noteHits = await MapNoteHitsAsync(userId, notes.Select(n => (n.Id, n.Title, (string?)n.Content, n.ParentId)).ToList(), ct);

        var diagrams = Want("diagram")
            ? await db.Diagrams.AsNoTracking()
                .Where(d => d.UserId == userId && (term.Length == 0 || EF.Functions.Like(d.Title, like, "\\")))
                .OrderBy(d => d.Title)
                .Take(limit)
                .Select(d => new { d.Id, d.Title, d.Graph })
                .ToListAsync(ct)
            : [];
        var diagramHits = diagrams
            .Select(d => new SearchHitDto("diagram", d.Id, d.Title, DiagramRules.Preview(d.Graph)))
            .ToList();

        var trips = Want("trip")
            ? await db.Trips.AsNoTracking()
                .Where(trip => trip.UserId == userId && (term.Length == 0 || (
                    EF.Functions.Like(trip.Title, like, "\\")
                    || EF.Functions.Like(trip.Destination, like, "\\")
                    || (trip.Summary != null && EF.Functions.Like(trip.Summary, like, "\\"))
                    || trip.Stops.Any(stop => EF.Functions.Like(stop.Place, like, "\\")))))
                .OrderBy(trip => trip.StartDate)
                .Take(limit)
                .Select(trip => new SearchHitDto("trip", trip.Id, trip.Title, trip.Destination))
                .ToListAsync(ct)
            : [];

        var databases = Want("database")
            ? await db.Databases.AsNoTracking()
                .Where(item => item.UserId == userId && (term.Length == 0 || EF.Functions.Like(item.Title, like, "\\")))
                .OrderBy(item => item.Title)
                .Take(limit)
                .Select(item => new SearchHitDto("database", item.Id, item.Title, item.View))
                .ToListAsync(ct)
            : [];

        var rows = Want("row") || kind.Length == 0
            ? (await db.DatabaseRows.AsNoTracking()
                .Where(row => row.Database!.UserId == userId && (term.Length == 0 || EF.Functions.Like(row.Title, like, "\\") || EF.Functions.Like(row.ValuesJson, like, "\\") || EF.Functions.Like(row.Content, like, "\\")))
                .OrderBy(row => row.Title)
                .Take(limit)
                .Select(row => new { row.Id, row.Title, row.DatabaseId, Database = row.Database!.Title })
                .ToListAsync(ct))
                .Select(row => new SearchHitDto("row", row.Id, row.Title, row.DatabaseId.ToString("D")))
                .ToList()
            : [];

        var templates = Want("template")
            ? await db.NoteTemplates.AsNoTracking()
                .Where(t => t.UserId == userId && (term.Length == 0 || EF.Functions.Like(t.SearchText, like, "\\")))
                .OrderBy(t => t.Title)
                .Take(limit)
                .Select(t => new SearchHitDto("template", t.Id, t.Title, t.Summary))
                .ToListAsync(ct)
            : [];
        var templateHits = Want("template")
            ? TemplateCatalog.All(query.Language)
                .Select(TemplateCatalog.ToListItem)
                .Where(t =>
                    term.Length == 0
                    || t.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || (t.Summary?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (t.Preview?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false))
                .OrderBy(t => t.Title)
                .Take(limit)
                .Select(t => new SearchHitDto("template", t.Id, t.Title, t.BuiltIn ? t.Key : t.Summary))
                .Concat(templates)
                .Take(limit)
                .ToList()
            : [];

        return tasks.Concat(events).Concat(noteHits).Concat(diagramHits).Concat(trips).Concat(databases).Concat(rows).Concat(templateHits).Take(limit).ToList();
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
            .Where(n => n.UserId == userId)
            .Select(n => new { n.Id, n.Title, n.Content, n.SearchText, n.ParentId })
            .ToListAsync(ct);
        var parentIds = notes.Where(n => n.ParentId is not null).Select(n => n.ParentId!.Value).Distinct().ToList();
        var parentTitles = parentIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Notes.AsNoTracking()
                .Where(n => n.UserId == userId && parentIds.Contains(n.Id))
                .ToDictionaryAsync(n => n.Id, n => n.Title, ct);

        var noteItems = notes.Select(n =>
        {
            var preview = NoteHtml.Preview(n.Content);
            var detail = n.ParentId is { } parentId && parentTitles.TryGetValue(parentId, out var parentTitle)
                ? parentTitle
                : preview;
            return new SearchCatalogItemDto("note", n.Id, n.Title, detail, SearchIndex.Clip(n.SearchText));
        });

        var diagrams = await db.Diagrams.AsNoTracking()
            .Where(d => d.UserId == userId)
            .Select(d => new { d.Id, d.Title, d.Graph })
            .ToListAsync(ct);
        var diagramItems = diagrams.Select(d => new SearchCatalogItemDto("diagram", d.Id, d.Title, DiagramRules.Preview(d.Graph), d.Title));

        var trips = await db.Trips.AsNoTracking()
            .Where(trip => trip.UserId == userId)
            .Select(trip => new
            {
                trip.Id,
                trip.Title,
                trip.Destination,
                trip.Summary,
                Places = trip.Stops.Select(stop => stop.Place).ToList()
            })
            .ToListAsync(ct);
        var tripItems = trips.Select(trip => new SearchCatalogItemDto(
            "trip",
            trip.Id,
            trip.Title,
            trip.Destination,
            SearchIndex.Clip(string.Join(" ", new[] { trip.Destination, trip.Summary }.Concat(trip.Places).Where(part => !string.IsNullOrWhiteSpace(part))))));

        var databases = await db.Databases.AsNoTracking()
            .Where(item => item.UserId == userId)
            .Select(item => new SearchCatalogItemDto("database", item.Id, item.Title, item.View, item.Title))
            .ToListAsync(ct);

        var customTemplates = await db.NoteTemplates.AsNoTracking()
            .Where(t => t.UserId == userId)
            .Select(t => new { t.Id, t.Title, t.Summary, t.SearchText })
            .ToListAsync(ct);
        var templateItems = TemplateCatalog.All(language)
            .Select(p => new SearchCatalogItemDto("template", p.Id, p.Title, p.Summary, SearchIndex.Clip(NoteHtml.PlainText(p.Content))))
            .Concat(customTemplates.Select(t => new SearchCatalogItemDto("template", t.Id, t.Title, t.Summary, SearchIndex.Clip(t.SearchText))));

        return tasks.Concat(events).Concat(noteItems).Concat(diagramItems).Concat(tripItems).Concat(databases).Concat(templateItems).ToList();
    }

    private async Task<List<SearchHitDto>> MapNoteHitsAsync(
        string userId,
        IReadOnlyList<(Guid Id, string Title, string? Content, Guid? ParentId)> notes,
        CancellationToken ct)
    {
        var parentIds = notes.Where(n => n.ParentId is not null).Select(n => n.ParentId!.Value).Distinct().ToList();
        var parentTitles = parentIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Notes.AsNoTracking()
                .Where(n => n.UserId == userId && parentIds.Contains(n.Id))
                .ToDictionaryAsync(n => n.Id, n => n.Title, ct);
        return notes.Select(n =>
        {
            var preview = NoteHtml.Preview(n.Content);
            var detail = n.ParentId is { } parentId && parentTitles.TryGetValue(parentId, out var parentTitle)
                ? parentTitle
                : preview;
            return new SearchHitDto("note", n.Id, n.Title, detail);
        }).ToList();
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
