using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Identity;

namespace NoteValut.Infrastructure.Services;

public sealed class PageAccessService(
    NoteValutDbContext db,
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole> roles) : IPageAccessService
{
    public async Task EnsureDefaultsAsync(CancellationToken ct = default)
    {
        var existing = await db.RolePageGrants.ToListAsync(ct);
        var known = existing
            .Select(grant => (grant.Role, grant.PageId))
            .ToHashSet();
        var pagesWithRows = existing.Select(grant => grant.PageId).ToHashSet(StringComparer.Ordinal);
        var added = false;

        foreach (var page in VaultPages.All)
        {
            if (pagesWithRows.Contains(page.Id))
            {
                continue;
            }

            foreach (var role in VaultPages.DefaultRoles(page.Id))
            {
                if (known.Add((role, page.Id)))
                {
                    db.RolePageGrants.Add(new RolePageGrant { Role = role, PageId = page.Id });
                    added = true;
                }
            }
        }

        if (added)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<IReadOnlyList<string>> GetRolesAsync(string userId, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return [];
        }

        var assigned = await users.GetRolesAsync(user);
        return OrderRoles(assigned);
    }

    public async Task<bool> CanManageAccessAsync(string userId, CancellationToken ct = default) =>
        VaultRoles.CanManageAccess(await GetRolesAsync(userId, ct));

    public async Task<bool> CanAccessPageAsync(string userId, string pageId, CancellationToken ct = default)
    {
        if (!VaultPages.IsKnown(pageId) || string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        var roles = await GetRolesAsync(userId, ct);
        if (VaultRoles.IsSuperAdmin(roles))
        {
            return true;
        }

        var page = VaultPages.Find(pageId)!;
        if (page.AlwaysOpen)
        {
            return true;
        }

        if (page.Id == VaultPages.Permissions)
        {
            return VaultRoles.CanManageAccess(roles);
        }

        await EnsureDefaultsAsync(ct);
        var grants = await db.RolePageGrants
            .Where(grant => grant.PageId == pageId)
            .Select(grant => grant.Role)
            .ToListAsync(ct);

        if (roles.Count == 0)
        {
            return grants.Contains(VaultRoles.User, StringComparer.Ordinal);
        }

        return grants.Any(role => roles.Contains(role, StringComparer.Ordinal));
    }

    public async Task<bool> CanAccessPathAsync(string userId, string path, CancellationToken ct = default)
    {
        var pageId = VaultPages.FromRequestPath(path);
        return pageId is null || await CanAccessPageAsync(userId, pageId, ct);
    }

    public async Task<IReadOnlySet<string>> AllowedPagesAsync(string userId, CancellationToken ct = default)
    {
        var allowed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in VaultPages.All)
        {
            if (await CanAccessPageAsync(userId, page.Id, ct))
            {
                allowed.Add(page.Id);
            }
        }

        return allowed;
    }

    public async Task<AccessBoardDto> GetBoardAsync(string actorId, string? search = null, CancellationToken ct = default)
    {
        await RequireManagerAsync(actorId, ct);
        var actorRoles = await GetRolesAsync(actorId, ct);
        return await BuildBoardAsync(VaultRoles.IsSuperAdmin(actorRoles), search, ct);
    }

    public Task<AccessBoardDto> GetConsoleBoardAsync(bool super, string? search = null, CancellationToken ct = default) =>
        BuildBoardAsync(super, search, ct);

    private async Task<AccessBoardDto> BuildBoardAsync(bool super, string? search, CancellationToken ct)
    {
        await EnsureDefaultsAsync(ct);
        var query = users.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(user =>
                (user.Email != null && user.Email.Contains(term))
                || user.DisplayName.Contains(term));
        }

        var accounts = await query
            .OrderBy(user => user.DisplayName)
            .ThenBy(user => user.Email)
            .Take(80)
            .ToListAsync(ct);

        var rows = new List<VaultAccountDto>(accounts.Count);
        foreach (var account in accounts)
        {
            var assigned = await users.GetRolesAsync(account);
            rows.Add(new VaultAccountDto(
                account.Id,
                account.Email ?? "",
                account.DisplayName,
                OrderRoles(assigned)));
        }

        var custom = await CustomRolesAsync(ct);
        var stored = await db.RolePageGrants.AsNoTracking().ToListAsync(ct);
        var grants = new List<PageGrantDto>();
        foreach (var page in VaultPages.All)
        {
            foreach (var role in VaultRoles.All.Concat(custom))
            {
                var locked = VaultPages.IsLocked(page.Id, role);
                var allowed = locked
                    ? DefaultAllowed(page, role)
                    : stored.Any(grant => grant.PageId == page.Id && grant.Role == role);
                if (page.Id == VaultPages.Permissions)
                {
                    allowed = role is VaultRoles.Admin or VaultRoles.SuperAdmin;
                }

                grants.Add(new PageGrantDto(page.Id, role, allowed, locked));
            }
        }

        return new AccessBoardDto(rows, grants, super, custom);
    }

    public async Task SetAccountRoleAsync(string actorId, string targetId, string role, bool assigned, CancellationToken ct = default)
    {
        await RequireManagerAsync(actorId, ct);
        var actorRoles = await GetRolesAsync(actorId, ct);
        await SetAccountRoleCoreAsync(VaultRoles.IsSuperAdmin(actorRoles), targetId, role, assigned, ct);
    }

    public Task SetConsoleAccountRoleAsync(bool super, string targetId, string role, bool assigned, CancellationToken ct = default) =>
        SetAccountRoleCoreAsync(super, targetId, role, assigned, ct);

    private async Task SetAccountRoleCoreAsync(bool super, string targetId, string role, bool assigned, CancellationToken ct)
    {
        var custom = !VaultRoles.IsBuiltIn(role) && await roles.RoleExistsAsync(role);
        if (role is not (VaultRoles.Admin or VaultRoles.SuperAdmin) && !custom)
        {
            throw new InvalidOperationException("That role cannot be changed here.");
        }

        if (role == VaultRoles.SuperAdmin && !super)
        {
            throw new InvalidOperationException("Only a super admin can change the super admin role.");
        }

        var target = await users.FindByIdAsync(targetId)
            ?? throw new InvalidOperationException("That account is gone.");

        var currently = await users.IsInRoleAsync(target, role);
        if (assigned == currently)
        {
            return;
        }

        if (!assigned && role == VaultRoles.SuperAdmin)
        {
            var supers = await users.GetUsersInRoleAsync(VaultRoles.SuperAdmin);
            if (supers.Count <= 1)
            {
                throw new InvalidOperationException("The last super admin has to keep that role.");
            }
        }

        IdentityResult result = assigned
            ? await users.AddToRoleAsync(target, role)
            : await users.RemoveFromRoleAsync(target, role);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join(" ", result.Errors.Select(error => error.Description)));
        }
    }

    public async Task SetPageGrantAsync(string actorId, string pageId, string role, bool allowed, CancellationToken ct = default)
    {
        await RequireManagerAsync(actorId, ct);
        var actorRoles = await GetRolesAsync(actorId, ct);
        await SetPageGrantCoreAsync(VaultRoles.IsSuperAdmin(actorRoles), pageId, role, allowed, ct);
    }

    public Task SetConsolePageGrantAsync(bool super, string pageId, string role, bool allowed, CancellationToken ct = default) =>
        SetPageGrantCoreAsync(super, pageId, role, allowed, ct);

    private async Task SetPageGrantCoreAsync(bool super, string pageId, string role, bool allowed, CancellationToken ct)
    {
        var knownRole = VaultRoles.IsBuiltIn(role) || await roles.RoleExistsAsync(role);
        if (!VaultPages.IsKnown(pageId) || !knownRole || VaultRoles.IsBuiltInName(role) && !VaultRoles.IsBuiltIn(role))
        {
            throw new InvalidOperationException("That page or role is not valid.");
        }

        if (VaultPages.IsLocked(pageId, role))
        {
            throw new InvalidOperationException("That page stays as it is for this role.");
        }

        if (!super && role == VaultRoles.Admin)
        {
            throw new InvalidOperationException("Only a super admin can change admin page access.");
        }

        if (pageId == VaultPages.Logs && !super)
        {
            throw new InvalidOperationException("Only a super admin can open the logs to another role.");
        }

        await EnsureDefaultsAsync(ct);
        var existing = await db.RolePageGrants
            .FirstOrDefaultAsync(grant => grant.PageId == pageId && grant.Role == role, ct);

        if (allowed && existing is null)
        {
            db.RolePageGrants.Add(new RolePageGrant { Role = role, PageId = pageId });
            await db.SaveChangesAsync(ct);
        }
        else if (!allowed && existing is not null)
        {
            db.RolePageGrants.Remove(existing);
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task RequireManagerAsync(string actorId, CancellationToken ct)
    {
        if (!await CanManageAccessAsync(actorId, ct))
        {
            throw new InvalidOperationException("Only an admin can change access.");
        }
    }

    private static bool DefaultAllowed(VaultPageInfo page, string role)
    {
        if (role == VaultRoles.SuperAdmin || page.AlwaysOpen)
        {
            return true;
        }

        if (page.Id == VaultPages.Permissions)
        {
            return role is VaultRoles.Admin or VaultRoles.SuperAdmin;
        }

        if (page.Id == VaultPages.Logs || !VaultRoles.IsBuiltIn(role))
        {
            return false;
        }

        return true;
    }

    public async Task<string> CreateCustomRoleAsync(string actorId, string name, CancellationToken ct = default)
    {
        await RequireManagerAsync(actorId, ct);
        return await CreateCustomRoleCoreAsync(name, ct);
    }

    public Task<string> CreateConsoleCustomRoleAsync(string name, CancellationToken ct = default) =>
        CreateCustomRoleCoreAsync(name, ct);

    private async Task<string> CreateCustomRoleCoreAsync(string name, CancellationToken ct)
    {
        var normalized = VaultRoles.NormalizeCustomName(name)
            ?? throw new InvalidOperationException("Use a short permission name with letters or numbers.");

        if (await roles.RoleExistsAsync(normalized) || VaultRoles.IsBuiltInName(normalized))
        {
            throw new InvalidOperationException("That permission already exists.");
        }

        var custom = await CustomRolesAsync(ct);
        if (custom.Count >= VaultRoles.CustomRoleLimit)
        {
            throw new InvalidOperationException("You can keep at most 16 custom permissions.");
        }

        var created = await roles.CreateAsync(new IdentityRole(normalized));
        if (!created.Succeeded)
        {
            throw new InvalidOperationException(string.Join(" ", created.Errors.Select(error => error.Description)));
        }

        return normalized;
    }

    public async Task<string> RenameCustomRoleAsync(string actorId, string name, string nextName, CancellationToken ct = default)
    {
        await RequireManagerAsync(actorId, ct);
        return await RenameCustomRoleCoreAsync(name, nextName, ct);
    }

    public Task<string> RenameConsoleCustomRoleAsync(string name, string nextName, CancellationToken ct = default) =>
        RenameCustomRoleCoreAsync(name, nextName, ct);

    private async Task<string> RenameCustomRoleCoreAsync(string name, string nextName, CancellationToken ct)
    {
        if (VaultRoles.IsBuiltInName(name) || string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("That role cannot be changed here.");
        }

        var normalized = VaultRoles.NormalizeCustomName(nextName)
            ?? throw new InvalidOperationException("Use a short permission name with letters or numbers.");
        var role = await roles.FindByNameAsync(name.Trim())
            ?? throw new InvalidOperationException("That permission is gone.");

        if (string.Equals(role.Name, normalized, StringComparison.Ordinal))
        {
            return normalized;
        }

        if (await roles.RoleExistsAsync(normalized) || VaultRoles.IsBuiltInName(normalized))
        {
            throw new InvalidOperationException("That permission already exists.");
        }

        var previous = role.Name!;
        role.Name = normalized;
        role.NormalizedName = normalized.ToUpperInvariant();
        var updated = await roles.UpdateAsync(role);
        if (!updated.Succeeded)
        {
            throw new InvalidOperationException(string.Join(" ", updated.Errors.Select(error => error.Description)));
        }

        var grants = await db.RolePageGrants.Where(grant => grant.Role == previous).ToListAsync(ct);
        foreach (var grant in grants)
        {
            db.RolePageGrants.Remove(grant);
            db.RolePageGrants.Add(new RolePageGrant { Role = normalized, PageId = grant.PageId });
        }

        foreach (var share in await db.ContentShares.Where(item => item.Role == previous).ToListAsync(ct))
        {
            share.Role = normalized;
        }

        foreach (var invite in await db.AccountInvites.Where(item => item.Role == previous && item.AcceptedAt == null).ToListAsync(ct))
        {
            invite.Role = normalized;
        }

        await db.SaveChangesAsync(ct);
        return normalized;
    }

    public async Task DeleteCustomRoleAsync(string actorId, string name, CancellationToken ct = default)
    {
        await RequireManagerAsync(actorId, ct);
        await DeleteCustomRoleCoreAsync(name, ct);
    }

    public Task DeleteConsoleCustomRoleAsync(string name, CancellationToken ct = default) =>
        DeleteCustomRoleCoreAsync(name, ct);

    private async Task DeleteCustomRoleCoreAsync(string name, CancellationToken ct)
    {
        if (VaultRoles.IsBuiltInName(name) || string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("That role cannot be changed here.");
        }

        var role = await roles.FindByNameAsync(name.Trim())
            ?? throw new InvalidOperationException("That permission is gone.");

        var members = await users.GetUsersInRoleAsync(role.Name!);
        foreach (var member in members)
        {
            var removed = await users.RemoveFromRoleAsync(member, role.Name!);
            if (!removed.Succeeded)
            {
                throw new InvalidOperationException(string.Join(" ", removed.Errors.Select(error => error.Description)));
            }
        }

        var grants = await db.RolePageGrants.Where(grant => grant.Role == role.Name).ToListAsync(ct);
        db.RolePageGrants.RemoveRange(grants);
        db.ContentShares.RemoveRange(await db.ContentShares.Where(share => share.Role == role.Name).ToListAsync(ct));
        db.AccountInvites.RemoveRange(await db.AccountInvites.Where(invite => invite.Role == role.Name && invite.AcceptedAt == null).ToListAsync(ct));
        await db.SaveChangesAsync(ct);

        var deleted = await roles.DeleteAsync(role);
        if (!deleted.Succeeded)
        {
            throw new InvalidOperationException(string.Join(" ", deleted.Errors.Select(error => error.Description)));
        }
    }

    private async Task<IReadOnlyList<string>> CustomRolesAsync(CancellationToken ct)
    {
        var names = await roles.Roles
            .AsNoTracking()
            .Select(role => role.Name)
            .ToListAsync(ct);
        return names
            .Where(name => !string.IsNullOrWhiteSpace(name) && !VaultRoles.IsBuiltInName(name))
            .Select(name => name!)
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static IReadOnlyList<string> OrderRoles(IEnumerable<string> assigned) =>
        assigned
            .Where(role => !string.IsNullOrWhiteSpace(role))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(role =>
            {
                var index = Array.IndexOf(VaultRoles.All, role);
                return index < 0 ? VaultRoles.All.Length : index;
            })
            .ThenBy(role => role, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
}
