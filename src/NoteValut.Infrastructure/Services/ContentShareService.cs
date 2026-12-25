using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Identity;

namespace NoteValut.Infrastructure.Services;

public sealed class ContentShareService(
    NoteValutDbContext db,
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole> roles) : IContentShareService
{
    public async Task<ContentAccessDto?> OpenAsync(string viewerId, string kind, Guid itemId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(viewerId) || !ContentKinds.IsKnown(kind))
        {
            return null;
        }

        var ownerId = await OwnerOfAsync(kind, itemId, ct);
        if (ownerId is null)
        {
            return null;
        }

        var owner = await users.FindByIdAsync(ownerId);
        var ownerName = owner?.DisplayName ?? owner?.Email ?? "";
        if (ownerId == viewerId)
        {
            return new ContentAccessDto(ownerId, ownerName, true, false);
        }

        var viewer = await users.FindByIdAsync(viewerId);
        if (viewer is null)
        {
            return null;
        }

        var assigned = await users.GetRolesAsync(viewer);
        var grants = await db.ContentShares.AsNoTracking()
            .Where(share => share.Kind == kind && share.ItemId == itemId && share.OwnerId == ownerId)
            .ToListAsync(ct);
        var matched = grants.Where(share => assigned.Contains(share.Role, StringComparer.Ordinal)).ToList();
        if (matched.Count == 0)
        {
            return null;
        }

        return new ContentAccessDto(ownerId, ownerName, matched.Any(share => share.CanEdit), true);
    }

    public async Task<IReadOnlyList<ContentShareGrantDto>> ListGrantsAsync(string ownerId, string kind, Guid itemId, CancellationToken ct = default)
    {
        await RequireOwnerAsync(ownerId, kind, itemId, ct);
        var grants = await db.ContentShares.AsNoTracking()
            .Where(share => share.OwnerId == ownerId && share.Kind == kind && share.ItemId == itemId)
            .OrderBy(share => share.Role)
            .ToListAsync(ct);
        return grants.Select(share => new ContentShareGrantDto(share.Role, share.CanEdit)).ToList();
    }

    public async Task SetGrantAsync(string ownerId, string kind, Guid itemId, string role, bool canEdit, bool assigned, CancellationToken ct = default)
    {
        await RequireOwnerAsync(ownerId, kind, itemId, ct);
        if (!await RoleExistsAsync(role, ct))
        {
            throw new InvalidOperationException("That page or role is not valid.");
        }

        var existing = await db.ContentShares
            .FirstOrDefaultAsync(share => share.OwnerId == ownerId && share.Kind == kind && share.ItemId == itemId && share.Role == role, ct);

        if (!assigned)
        {
            if (existing is not null)
            {
                db.ContentShares.Remove(existing);
                await db.SaveChangesAsync(ct);
            }

            return;
        }

        if (existing is null)
        {
            db.ContentShares.Add(new Domain.Entities.ContentShare
            {
                OwnerId = ownerId,
                Kind = kind,
                ItemId = itemId,
                Role = role,
                CanEdit = canEdit
            });
        }
        else
        {
            existing.CanEdit = canEdit;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<SharedItemDto>> ListIncomingAsync(string viewerId, string kind, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(viewerId) || !ContentKinds.IsKnown(kind))
        {
            return [];
        }

        var viewer = await users.FindByIdAsync(viewerId);
        if (viewer is null)
        {
            return [];
        }

        var assigned = await users.GetRolesAsync(viewer);
        if (assigned.Count == 0)
        {
            return [];
        }

        var grants = await db.ContentShares.AsNoTracking()
            .Where(share => share.Kind == kind && share.OwnerId != viewerId && assigned.Contains(share.Role))
            .ToListAsync(ct);
        if (grants.Count == 0)
        {
            return [];
        }

        var itemIds = grants.Select(share => share.ItemId).Distinct().ToList();
        var owners = grants.Select(share => share.OwnerId).Distinct().ToList();
        var names = await users.Users.AsNoTracking()
            .Where(user => owners.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => string.IsNullOrWhiteSpace(user.DisplayName) ? user.Email ?? "" : user.DisplayName, ct);

        var rows = new List<SharedItemDto>();
        if (kind == ContentKinds.Note)
        {
            var notes = await db.Notes.AsNoTracking().Where(note => itemIds.Contains(note.Id)).ToListAsync(ct);
            foreach (var note in notes)
            {
                var edit = grants.Any(share => share.ItemId == note.Id && share.CanEdit);
                rows.Add(new SharedItemDto(note.Id, kind, note.Title, names.GetValueOrDefault(note.UserId, ""), edit, note.UpdatedAt));
            }
        }
        else if (kind == ContentKinds.Database)
        {
            var items = await db.Databases.AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToListAsync(ct);
            foreach (var item in items)
            {
                var edit = grants.Any(share => share.ItemId == item.Id && share.CanEdit);
                rows.Add(new SharedItemDto(item.Id, kind, item.Title, names.GetValueOrDefault(item.UserId, ""), edit, item.UpdatedAt));
            }
        }
        else
        {
            var tasks = await db.Tasks.AsNoTracking().Where(task => itemIds.Contains(task.Id)).ToListAsync(ct);
            foreach (var task in tasks)
            {
                var edit = grants.Any(share => share.ItemId == task.Id && share.CanEdit);
                rows.Add(new SharedItemDto(task.Id, kind, task.Title, names.GetValueOrDefault(task.UserId, ""), edit, task.UpdatedAt));
            }
        }

        return rows
            .OrderByDescending(item => item.UpdatedAt)
            .ThenBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<string>> ShareRolesAsync(CancellationToken ct = default)
    {
        var custom = await roles.Roles.AsNoTracking().Select(role => role.Name).ToListAsync(ct);
        return VaultRoles.All
            .Concat(custom.Where(name => !string.IsNullOrWhiteSpace(name) && !VaultRoles.IsBuiltInName(name)).Select(name => name!))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    public async Task<bool> CanOpenNoteFileAsync(string viewerId, Guid fileId, CancellationToken ct = default)
    {
        var file = await db.NoteFiles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == fileId, ct);
        if (file is null)
        {
            return false;
        }

        var access = await OpenAsync(viewerId, ContentKinds.Note, file.NoteId, ct);
        return access is not null && access.OwnerId == file.UserId;
    }

    public async Task<bool> CanOpenVaultFileAsync(string viewerId, Guid fileId, CancellationToken ct = default)
    {
        var file = await db.VaultFiles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == fileId, ct);
        if (file is null)
        {
            return false;
        }

        if (file.UserId == viewerId)
        {
            return true;
        }

        var viewer = await users.FindByIdAsync(viewerId);
        if (viewer is null)
        {
            return false;
        }

        var assigned = await users.GetRolesAsync(viewer);
        return await db.ContentShares.AsNoTracking().AnyAsync(
            share => share.Kind == ContentKinds.Database && share.OwnerId == file.UserId && assigned.Contains(share.Role),
            ct);
    }

    private async Task RequireOwnerAsync(string ownerId, string kind, Guid itemId, CancellationToken ct)
    {
        if (!ContentKinds.IsKnown(kind))
        {
            throw new InvalidOperationException("That page or role is not valid.");
        }

        var found = await OwnerOfAsync(kind, itemId, ct);
        if (found != ownerId)
        {
            throw new InvalidOperationException("This page is gone.");
        }
    }

    private async Task<string?> OwnerOfAsync(string kind, Guid itemId, CancellationToken ct) => kind switch
    {
        ContentKinds.Note => await db.Notes.AsNoTracking().Where(note => note.Id == itemId).Select(note => note.UserId).FirstOrDefaultAsync(ct),
        ContentKinds.Database => await db.Databases.AsNoTracking().Where(item => item.Id == itemId).Select(item => item.UserId).FirstOrDefaultAsync(ct),
        ContentKinds.Task => await db.Tasks.AsNoTracking().Where(task => task.Id == itemId).Select(task => task.UserId).FirstOrDefaultAsync(ct),
        _ => null
    };

    private async Task<bool> RoleExistsAsync(string role, CancellationToken ct)
    {
        if (VaultRoles.IsBuiltIn(role))
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(role) && await roles.RoleExistsAsync(role);
    }
}
