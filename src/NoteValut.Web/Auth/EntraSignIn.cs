using Microsoft.AspNetCore.Identity;
using NoteValut.Application.Validation;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Identity;

namespace NoteValut.Web.Auth;

public sealed record EntraSignInResult(AuthResponse? Auth, string? Error);

public sealed partial class JwtTokenService
{
    public async Task<EntraSignInResult> SignInFromEntraAsync(
        string providerKey,
        string email,
        string? displayName,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(providerKey) || string.IsNullOrWhiteSpace(email))
        {
            return new EntraSignInResult(null, "entra-email");
        }

        var normalizedEmail = AuthRules.NormalizeEmail(email);
        if (string.Equals(normalizedEmail, DatabaseSeeder.DemoEmail, StringComparison.OrdinalIgnoreCase))
        {
            return new EntraSignInResult(null, "entra-demo");
        }

        var linked = await users.FindByLoginAsync(EntraClaims.Provider, providerKey);
        if (linked is not null)
        {
            if (string.Equals(linked.Email, DatabaseSeeder.DemoEmail, StringComparison.OrdinalIgnoreCase))
            {
                return new EntraSignInResult(null, "entra-demo");
            }

            await EnsureConfirmedAsync(linked);
            await DatabaseSeeder.EnsureUserRoleAsync(users, linked);
            await users.ResetAccessFailedCountAsync(linked);
            await DatabaseSeeder.EnsureStarterWorkspaceAsync(db, linked.Id, ct);
            return new EntraSignInResult(await IssueAsync(linked, ct), null);
        }

        var user = await FindUserAsync(normalizedEmail);
        if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = normalizedEmail,
                Email = normalizedEmail,
                EmailConfirmed = true,
                DisplayName = CleanName(displayName, normalizedEmail),
                OnboardingCompleted = false
            };
            var created = await users.CreateAsync(user);
            if (!created.Succeeded)
            {
                return new EntraSignInResult(null, "entra");
            }

            await DatabaseSeeder.EnsureUserRoleAsync(users, user);
        }
        else
        {
            await EnsureConfirmedAsync(user);
            if (string.IsNullOrWhiteSpace(user.DisplayName))
            {
                user.DisplayName = CleanName(displayName, normalizedEmail);
                await users.UpdateAsync(user);
            }
        }

        var login = await users.AddLoginAsync(user, new UserLoginInfo(EntraClaims.Provider, providerKey, "Microsoft Entra"));
        if (!login.Succeeded)
        {
            return new EntraSignInResult(null, "entra");
        }

        await DatabaseSeeder.EnsureUserRoleAsync(users, user);
        await users.ResetAccessFailedCountAsync(user);
        await DatabaseSeeder.EnsureStarterWorkspaceAsync(db, user.Id, ct);
        return new EntraSignInResult(await IssueAsync(user, ct), null);
    }

    private async Task EnsureConfirmedAsync(ApplicationUser user)
    {
        if (user.EmailConfirmed)
        {
            return;
        }

        user.EmailConfirmed = true;
        await users.UpdateAsync(user);
    }

    private static string CleanName(string? displayName, string email)
    {
        var name = displayName?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            var at = email.IndexOf('@');
            name = at > 0 ? email[..at] : email;
        }

        return name.Length <= 80 ? name : name[..80];
    }
}
