using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Validation;

namespace NoteValut.Admin.Auth;

public sealed class AdminDirectory(AdminDbContext db)
{
    public Task<AdminOperator?> FindByIdAsync(string id) =>
        db.Operators.FirstOrDefaultAsync(item => item.Id == id);

    public Task<AdminOperator?> FindByEmailAsync(string email)
    {
        var normalized = Normalize(email);
        return db.Operators.FirstOrDefaultAsync(item => item.NormalizedEmail == normalized);
    }

    public Task<List<AdminOperator>> ListAsync() =>
        db.Operators.OrderBy(item => item.Email).ToListAsync();

    public async Task<AdminOperator> RequireAsync(string id)
    {
        var user = await FindByIdAsync(id) ?? throw new InvalidOperationException("Sign in again.");
        if (user.IsLocked)
        {
            throw new InvalidOperationException("That admin account is locked.");
        }

        return user;
    }

    public async Task<AdminOperator> CreateAsync(string email, string name, string password, string role)
    {
        var address = (email ?? "").Trim();
        if (address.Length is < 3 or > 256 || !address.Contains('@'))
        {
            throw new InvalidOperationException("Enter a valid email.");
        }

        if (!AdminRoles.IsKnown(role))
        {
            throw new InvalidOperationException("That admin role is not valid.");
        }

        var problem = AdminPasswords.Validate(password);
        if (problem is not null)
        {
            throw new InvalidOperationException(problem);
        }

        if (await FindByEmailAsync(address) is not null)
        {
            throw new InvalidOperationException("That admin email is already in use.");
        }

        var user = new AdminOperator
        {
            Email = address,
            NormalizedEmail = Normalize(address),
            DisplayName = string.IsNullOrWhiteSpace(name) ? address : name.Trim(),
            Role = role
        };
        user.PasswordHash = AdminPasswords.Hash(user, password);
        db.Operators.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    public async Task SetLockAsync(string actorId, string targetId, bool locked)
    {
        var actor = await RequireAsync(actorId);
        if (!actor.IsSuper)
        {
            throw new InvalidOperationException("Only a super admin can change admin accounts.");
        }

        if (string.Equals(actorId, targetId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("You cannot lock your own admin account.");
        }

        var target = await FindByIdAsync(targetId) ?? throw new InvalidOperationException("That admin account is gone.");
        if (locked && target.IsSuper)
        {
            var supers = await db.Operators.CountAsync(item => item.Role == AdminRoles.SuperAdmin && item.LockoutEndUtc == null);
            var stillOpen = target.LockoutEndUtc is null || target.LockoutEndUtc <= DateTime.UtcNow;
            if (stillOpen && supers <= 1)
            {
                throw new InvalidOperationException("The last super admin stays open.");
            }
        }

        target.LockoutEndUtc = locked ? DateTime.UtcNow.AddYears(80) : null;
        if (!locked)
        {
            target.AccessFailedCount = 0;
        }

        target.SecurityStamp = Guid.NewGuid().ToString("N");
        await RevokeOperatorSessionsAsync(target.Id);
        await db.SaveChangesAsync();
    }

    public async Task ChangePasswordAsync(string actorId, string currentPassword, string nextPassword)
    {
        var actor = await RequireAsync(actorId);
        if (!AdminPasswords.Verify(actor, currentPassword))
        {
            throw new InvalidOperationException("The current password did not match.");
        }

        var problem = AdminPasswords.Validate(nextPassword);
        if (problem is not null)
        {
            throw new InvalidOperationException(problem);
        }

        if (AdminPasswords.Verify(actor, nextPassword))
        {
            throw new InvalidOperationException("Choose a different password.");
        }

        actor.PasswordHash = AdminPasswords.Hash(actor, nextPassword);
        actor.SecurityStamp = Guid.NewGuid().ToString("N");
        await RevokeOperatorSessionsAsync(actor.Id);
        await db.SaveChangesAsync();
    }

    public async Task RevokeSessionAsync(string sessionId)
    {
        var session = await db.Sessions.FirstOrDefaultAsync(item => item.Id == sessionId);
        if (session is null || session.RevokedAtUtc is not null)
        {
            return;
        }

        session.RevokedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task RevokeSessionForAsync(string actorId, string sessionId)
    {
        var actor = await RequireAsync(actorId);
        var session = await db.Sessions.FirstOrDefaultAsync(item => item.Id == sessionId);
        if (session is null || session.RevokedAtUtc is not null)
        {
            return;
        }

        if (!actor.IsSuper && !string.Equals(session.OperatorId, actor.Id, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Only a super admin can end another operator session.");
        }

        session.RevokedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task RevokeOperatorSessionsAsync(string operatorId)
    {
        var now = DateTime.UtcNow;
        var sessions = await db.Sessions
            .Where(item => item.OperatorId == operatorId && item.RevokedAtUtc == null)
            .ToListAsync();
        foreach (var session in sessions)
        {
            session.RevokedAtUtc = now;
        }
    }

    public async Task RevokeAllSessionsAsync(string actorId)
    {
        await RequireAsync(actorId);
        var actor = await FindByIdAsync(actorId) ?? throw new InvalidOperationException("Sign in again.");
        actor.SecurityStamp = Guid.NewGuid().ToString("N");
        await RevokeOperatorSessionsAsync(actor.Id);
        await db.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<AdminSession>> ActiveSessionsAsync()
    {
        var now = DateTime.UtcNow;
        var rows = await db.Sessions.AsNoTracking().ToListAsync();
        return rows
            .Where(item => item.RevokedAtUtc is null && item.ExpiresAtUtc > now)
            .OrderByDescending(item => item.CreatedAtUtc)
            .ToList();
    }

    public static string Normalize(string email) => AuthRules.NormalizeEmail(email).ToUpperInvariant();
}
