using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Identity;

namespace NoteValut.Infrastructure.Services;

public sealed class AccountInviteService(
    NoteValutDbContext db,
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole> roles,
    IPageAccessService access,
    IAppEmailSender email) : IAccountInviteService
{
    public async Task<IReadOnlyList<InviteDto>> ListAsync(string actorId, CancellationToken ct = default)
    {
        await RequireManagerAsync(actorId, ct);
        return await ListOpenAsync(ct);
    }

    private async Task<IReadOnlyList<InviteDto>> ListOpenAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var rows = await db.AccountInvites.AsNoTracking()
            .Where(invite => invite.AcceptedAt == null)
            .ToListAsync(ct);
        return rows
            .Where(invite => invite.ExpiresAt > now)
            .OrderByDescending(invite => invite.CreatedAt)
            .Take(40)
            .Select(invite => new InviteDto(invite.Id, invite.Email, invite.Role, invite.ExpiresAt))
            .ToList();
    }

    public async Task<InviteDto> CreateAsync(string actorId, string emailAddress, string role, string publicBase, string language, CancellationToken ct = default)
    {
        await RequireManagerAsync(actorId, ct);
        var address = (emailAddress ?? "").Trim();
        if (address.Length is < 3 or > 256 || !address.Contains('@'))
        {
            throw new InvalidOperationException("Enter a valid email.");
        }

        var chosen = string.IsNullOrWhiteSpace(role) ? VaultRoles.User : role.Trim();
        await EnsureInviteRoleAsync(actorId, chosen, ct);
        return await CreateInviteCoreAsync(actorId, address, chosen, publicBase, language, ct);
    }

    private async Task<InviteDto> CreateInviteCoreAsync(string actorId, string address, string chosen, string publicBase, string language, CancellationToken ct)
    {
        var existing = await users.FindByEmailAsync(address);
        if (existing is not null && existing.EmailConfirmed)
        {
            throw new InvalidOperationException("That email already has a workspace.");
        }

        var open = await db.AccountInvites
            .Where(invite => invite.Email == address && invite.AcceptedAt == null)
            .ToListAsync(ct);
        db.AccountInvites.RemoveRange(open);

        var invite = new Domain.Entities.AccountInvite
        {
            Email = address,
            Token = NewToken(),
            Role = chosen,
            InvitedBy = actorId,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(7)
        };
        db.AccountInvites.Add(invite);
        await db.SaveChangesAsync(ct);

        var link = $"{publicBase.TrimEnd('/')}/register?invite={Uri.EscapeDataString(invite.Token)}";
        var copy = Copy.For(language, chosen, link);
        await email.SendAsync(new AppEmailMessage(address, copy.Subject, copy.Html, copy.Text), ct);
        return new InviteDto(invite.Id, invite.Email, invite.Role, invite.ExpiresAt);
    }

    public async Task RevokeAsync(string actorId, Guid id, CancellationToken ct = default)
    {
        await RequireManagerAsync(actorId, ct);
        var invite = await db.AccountInvites.FirstOrDefaultAsync(item => item.Id == id && item.AcceptedAt == null, ct)
            ?? throw new InvalidOperationException("That invite is gone.");
        db.AccountInvites.Remove(invite);
        await db.SaveChangesAsync(ct);
    }

    public async Task<OpenInviteDto?> FindOpenAsync(string? token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 64)
        {
            return null;
        }

        var invite = await db.AccountInvites.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Token == token && item.AcceptedAt == null, ct);
        return invite is null || invite.ExpiresAt <= DateTimeOffset.UtcNow
            ? null
            : new OpenInviteDto(invite.Email, invite.Role, invite.Token);
    }

    public Task<IReadOnlyList<InviteDto>> ListConsoleAsync(CancellationToken ct = default) =>
        ListOpenAsync(ct);

    public async Task<InviteDto> CreateConsoleAsync(string actorId, bool super, string emailAddress, string role, string publicBase, string language, CancellationToken ct = default)
    {
        var address = (emailAddress ?? "").Trim();
        if (address.Length is < 3 or > 256 || !address.Contains('@'))
        {
            throw new InvalidOperationException("Enter a valid email.");
        }

        var chosen = string.IsNullOrWhiteSpace(role) ? VaultRoles.User : role.Trim();
        await EnsureInviteRoleCoreAsync(super, chosen, ct);
        return await CreateInviteCoreAsync(actorId, address, chosen, publicBase, language, ct);
    }

    public async Task RevokeConsoleAsync(Guid id, CancellationToken ct = default)
    {
        var invite = await db.AccountInvites.FirstOrDefaultAsync(item => item.Id == id && item.AcceptedAt == null, ct)
            ?? throw new InvalidOperationException("That invite is gone.");
        db.AccountInvites.Remove(invite);
        await db.SaveChangesAsync(ct);
    }

    public async Task AcceptAsync(string token, string userId, string emailAddress, CancellationToken ct = default)
    {
        var invite = await db.AccountInvites
            .FirstOrDefaultAsync(item => item.Token == token && item.AcceptedAt == null, ct);
        if (invite is null || invite.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            throw new InvalidOperationException("That invite is gone.");
        }

        if (!string.Equals(invite.Email, emailAddress.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Use the email from the invite.");
        }

        var user = await users.FindByIdAsync(userId)
            ?? throw new InvalidOperationException("That account is gone.");

        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            var updated = await users.UpdateAsync(user);
            if (!updated.Succeeded)
            {
                throw new InvalidOperationException(string.Join(" ", updated.Errors.Select(error => error.Description)));
            }
        }

        if (invite.Role != VaultRoles.User && !await users.IsInRoleAsync(user, invite.Role))
        {
            var added = await users.AddToRoleAsync(user, invite.Role);
            if (!added.Succeeded)
            {
                throw new InvalidOperationException(string.Join(" ", added.Errors.Select(error => error.Description)));
            }
        }

        invite.AcceptedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private async Task RequireManagerAsync(string actorId, CancellationToken ct)
    {
        if (!await access.CanManageAccessAsync(actorId, ct))
        {
            throw new InvalidOperationException("Only an admin can change access.");
        }
    }

    private async Task EnsureInviteRoleAsync(string actorId, string role, CancellationToken ct)
    {
        if (role == VaultRoles.User)
        {
            return;
        }

        var custom = !VaultRoles.IsBuiltIn(role) && await roles.RoleExistsAsync(role);
        if (role is not (VaultRoles.Admin or VaultRoles.SuperAdmin) && !custom)
        {
            throw new InvalidOperationException("That role cannot be changed here.");
        }

        var actorRoles = await access.GetRolesAsync(actorId, ct);
        await EnsureInviteRoleCoreAsync(VaultRoles.IsSuperAdmin(actorRoles), role, ct);
    }

    private async Task EnsureInviteRoleCoreAsync(bool super, string role, CancellationToken ct)
    {
        if (role == VaultRoles.User)
        {
            return;
        }

        var custom = !VaultRoles.IsBuiltIn(role) && await roles.RoleExistsAsync(role);
        if (role is not (VaultRoles.Admin or VaultRoles.SuperAdmin) && !custom)
        {
            throw new InvalidOperationException("That role cannot be changed here.");
        }

        if (role == VaultRoles.SuperAdmin && !super)
        {
            throw new InvalidOperationException("Only a super admin can change the super admin role.");
        }
    }

    private static string NewToken()
    {
        Span<byte> bytes = stackalloc byte[24];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private sealed record Copy(string Subject, string Html, string Text)
    {
        public static Copy For(string lang, string role, string link)
        {
            if (lang == "sk")
            {
                return new Copy(
                    "Pozvánka do Note-Valut",
                    $"<p>Boli ste pozvaní do Note-Valut s rolou {System.Net.WebUtility.HtmlEncode(role)}.</p><p><a href=\"{System.Net.WebUtility.HtmlEncode(link)}\">Otvoriť pozvánku</a></p>",
                    $"Boli ste pozvaní do Note-Valut s rolou {role}.\n\nOtvorte pozvánku:\n{link}\n");
            }

            return new Copy(
                "You are invited to Note-Valut",
                $"<p>You were invited to Note-Valut with the {System.Net.WebUtility.HtmlEncode(role)} role.</p><p><a href=\"{System.Net.WebUtility.HtmlEncode(link)}\">Open the invite</a></p>",
                $"You were invited to Note-Valut with the {role} role.\n\nOpen the invite:\n{link}\n");
        }
    }
}
