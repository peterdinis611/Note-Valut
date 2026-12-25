using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Identity;

namespace NoteValut.Infrastructure.Services;

public sealed class AccountDeletionService(
    NoteValutDbContext db,
    UserManager<ApplicationUser> users,
    IVaultBackupService backup,
    IHostEnvironment env,
    IConfiguration config) : IAccountDeletionService
{
    public async Task<IReadOnlyList<string>> DeleteAsync(string userId, string? password, string? confirmEmail, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return ["Sign in again to change this vault."];
        }

        if (string.Equals(user.Email, DatabaseSeeder.DemoEmail, StringComparison.OrdinalIgnoreCase))
        {
            return ["The demo account stays in place."];
        }

        if (!string.Equals((confirmEmail ?? "").Trim(), user.Email, StringComparison.OrdinalIgnoreCase))
        {
            return ["Type the account email to delete this vault."];
        }

        if (await users.HasPasswordAsync(user))
        {
            if (string.IsNullOrWhiteSpace(password) || !await users.CheckPasswordAsync(user, password))
            {
                return ["The current password did not match."];
            }
        }

        return await WipeAccountAsync(user, ct);
    }

    public async Task<IReadOnlyList<string>> DeleteByAdminAsync(string actorId, string targetUserId, CancellationToken ct = default)
    {
        var actor = await users.FindByIdAsync(actorId);
        if (actor is null)
        {
            return ["Sign in again to change this vault."];
        }

        var actorRoles = await users.GetRolesAsync(actor);
        if (!VaultRoles.CanManageAccess(actorRoles))
        {
            return ["Only an admin can change access."];
        }

        if (string.Equals(actorId, targetUserId, StringComparison.Ordinal))
        {
            return ["Delete your own account from the vault settings."];
        }

        var user = await users.FindByIdAsync(targetUserId);
        if (user is null)
        {
            return ["That account is gone."];
        }

        if (string.Equals(user.Email, DatabaseSeeder.DemoEmail, StringComparison.OrdinalIgnoreCase))
        {
            return ["The demo account stays in place."];
        }

        if (await users.IsInRoleAsync(user, VaultRoles.SuperAdmin) && !VaultRoles.IsSuperAdmin(actorRoles))
        {
            return ["Only a super admin can change the super admin role."];
        }

        return await WipeAccountAsync(user, ct);
    }

    public async Task<IReadOnlyList<string>> DeleteFromConsoleAsync(string targetUserId, bool operatorIsSuper, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(targetUserId);
        if (user is null)
        {
            return ["That account is gone."];
        }

        if (string.Equals(user.Email, DatabaseSeeder.DemoEmail, StringComparison.OrdinalIgnoreCase))
        {
            return ["The demo account stays in place."];
        }

        if (await users.IsInRoleAsync(user, VaultRoles.SuperAdmin) && !operatorIsSuper)
        {
            return ["Only a super admin can change the super admin role."];
        }

        return await WipeAccountAsync(user, ct);
    }

    private async Task<IReadOnlyList<string>> WipeAccountAsync(ApplicationUser user, CancellationToken ct)
    {
        if (await users.IsInRoleAsync(user, VaultRoles.SuperAdmin))
        {
            var supers = await users.GetUsersInRoleAsync(VaultRoles.SuperAdmin);
            if (supers.Count <= 1)
            {
                return ["The last SuperAdmin account stays in place."];
            }
        }

        await backup.WipeAsync(user.Id, ct);

        db.NoteComments.RemoveRange(await db.NoteComments.Where(item => item.UserId == user.Id).ToListAsync(ct));
        db.GoogleCalendarConnections.RemoveRange(await db.GoogleCalendarConnections.Where(item => item.UserId == user.Id).ToListAsync(ct));
        db.JiraConnections.RemoveRange(await db.JiraConnections.Where(item => item.UserId == user.Id).ToListAsync(ct));
        db.ClockifyConnections.RemoveRange(await db.ClockifyConnections.Where(item => item.UserId == user.Id).ToListAsync(ct));
        db.ClockifyTimeLogs.RemoveRange(await db.ClockifyTimeLogs.Where(item => item.UserId == user.Id).ToListAsync(ct));
        db.AiConnections.RemoveRange(await db.AiConnections.Where(item => item.UserId == user.Id).ToListAsync(ct));
        db.RefreshTokens.RemoveRange(await db.RefreshTokens.Where(item => item.UserId == user.Id).ToListAsync(ct));
        db.AccountInvites.RemoveRange(await db.AccountInvites
            .Where(item => item.InvitedBy == user.Id || item.Email == user.Email)
            .ToListAsync(ct));
        await db.SaveChangesAsync(ct);

        TryDeleteFolder(user.Id);

        var deleted = await users.DeleteAsync(user);
        return deleted.Succeeded ? [] : deleted.Errors.Select(error => error.Description).ToList();
    }

    private void TryDeleteFolder(string userId)
    {
        var safeUser = string.Concat(userId.Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_'));
        var root = config["Storage:FilesRoot"];
        var folder = Path.Combine(
            string.IsNullOrWhiteSpace(root) ? Path.Combine(env.ContentRootPath, "App_Data", "files") : root,
            safeUser);
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
