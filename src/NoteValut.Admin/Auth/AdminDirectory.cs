using Microsoft.EntityFrameworkCore;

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
        await db.SaveChangesAsync();
    }

    public static string Normalize(string email) => (email ?? "").Trim().ToUpperInvariant();
}
