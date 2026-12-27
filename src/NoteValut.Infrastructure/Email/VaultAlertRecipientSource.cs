using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Infrastructure.Identity;

namespace NoteValut.Infrastructure.Email;

public sealed class VaultAlertRecipientSource(IServiceScopeFactory scopes) : IAlertRecipientSource
{
    public async Task<IReadOnlyList<string>> ListAsync(CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var found = new List<string>();
        foreach (var role in new[] { VaultRoles.SuperAdmin, VaultRoles.Admin })
        {
            foreach (var user in await users.GetUsersInRoleAsync(role))
            {
                if (!string.IsNullOrWhiteSpace(user.Email))
                {
                    found.Add(user.Email);
                }
            }
        }

        return found;
    }
}
