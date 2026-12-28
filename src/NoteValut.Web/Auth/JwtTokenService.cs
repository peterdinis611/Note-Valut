using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NoteValut.Application.Validation;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Identity;
using NoteValut.Application.Common;

namespace NoteValut.Web.Auth;

public sealed partial class JwtTokenService(
    UserManager<ApplicationUser> users,
    NoteValutDbContext db,
    IOptions<JwtOptions> options)
{
    private readonly JwtOptions _jwt = options.Value;

    public async Task<AuthResponse?> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        var attempt = await TryLoginAsync(email, password, ct);
        return attempt.Auth;
    }

    public async Task<LoginAttempt> TryLoginAsync(string email, string password, CancellationToken ct = default)
    {
        var user = await FindUserAsync(AuthRules.NormalizeEmail(email));
        if (user is null)
        {
            _ = users.PasswordHasher.HashPassword(new ApplicationUser(), password);
            return new LoginAttempt(null, false);
        }

        var demo = string.Equals(user.Email, DatabaseSeeder.DemoEmail, StringComparison.OrdinalIgnoreCase);
        if (!demo && await users.IsLockedOutAsync(user))
        {
            return new LoginAttempt(null, false, true);
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            if (!demo)
            {
                await users.AccessFailedAsync(user);
                if (await users.IsLockedOutAsync(user))
                {
                    return new LoginAttempt(null, false, true);
                }
            }

            return new LoginAttempt(null, false);
        }

        if (!demo)
        {
            await users.ResetAccessFailedCountAsync(user);
        }

        if (!user.EmailConfirmed)
        {
            return new LoginAttempt(null, true);
        }

        return new LoginAttempt(await IssueAsync(user, ct), false);
    }

    public async Task<(ApplicationUser? User, IReadOnlyList<string> Errors)> RegisterAsync(string email, string password, string? displayName, CancellationToken ct = default)
    {
        var errors = AuthRules.ValidateRegister(email, password, displayName);
        if (errors.Count > 0)
        {
            return (null, errors);
        }

        var normalizedEmail = AuthRules.NormalizeEmail(email);
        var existing = await FindUserAsync(normalizedEmail);
        if (existing is not null)
        {
            if (!existing.EmailConfirmed)
            {
                return (existing, []);
            }

            return (null, ["That email already has a workspace."]);
        }

        var user = new ApplicationUser
        {
            UserName = normalizedEmail,
            Email = normalizedEmail,
            EmailConfirmed = false,
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? normalizedEmail : displayName.Trim(),
            OnboardingCompleted = false
        };
        var created = await users.CreateAsync(user, password);
        if (created.Succeeded)
        {
            await DatabaseSeeder.EnsureUserRoleAsync(users, user);
        }

        if (!created.Succeeded)
        {
            var descriptions = created.Errors.Select(error => error.Description).ToList();
            if (descriptions.Any(error =>
                    error.Contains("already taken", StringComparison.OrdinalIgnoreCase)
                    || error.Contains("already", StringComparison.OrdinalIgnoreCase)))
            {
                return (null, ["That email already has a workspace."]);
            }

            return (null, descriptions);
        }

        return (user, []);
    }

    public async Task<ApplicationUser?> FindByEmailAsync(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        return await FindUserAsync(AuthRules.NormalizeEmail(email));
    }

    public async Task<bool> ConfirmEmailAsync(string userId, string token)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return false;
        }

        if (user.EmailConfirmed)
        {
            return true;
        }

        var confirmed = await users.ConfirmEmailAsync(user, token);
        return confirmed.Succeeded;
    }

    public async Task<AuthResponse?> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        var hash = Hash(refreshToken);
        var stored = await db.RefreshTokens.Include(x => x.User).FirstOrDefaultAsync(x => x.TokenHash == hash, ct);
        if (stored is null || stored.User is null || !stored.User.EmailConfirmed)
        {
            return null;
        }

        if (stored.RevokedAtUtc is not null)
        {
            await RevokeAllAsync(stored.UserId, ct);
            return null;
        }

        if (stored.ExpiresAtUtc <= DateTime.UtcNow)
        {
            stored.RevokedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return null;
        }

        stored.RevokedAtUtc = DateTime.UtcNow;
        var issued = await IssueAsync(stored.User, ct, persist: false);
        var replacement = db.RefreshTokens.Local.First(x => x.TokenHash == Hash(issued.RefreshToken));
        stored.ReplacedById = replacement.Id;
        await db.SaveChangesAsync(ct);
        return issued;
    }

    public async Task RevokeAsync(string? refreshToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var hash = Hash(refreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(x => x.TokenHash == hash, ct);
        if (stored is null || stored.RevokedAtUtc is not null)
        {
            return;
        }

        stored.RevokedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task TryRefreshIfNeededAsync(HttpContext http, CancellationToken ct = default)
    {
        if (ShouldSkipRefresh(http.Request.Path))
        {
            return;
        }

        if (http.Request.Cookies.TryGetValue(AuthCookies.Access, out var access) && AccessStillValid(access))
        {
            return;
        }

        if (!http.Request.Cookies.TryGetValue(AuthCookies.Refresh, out var refresh) || string.IsNullOrWhiteSpace(refresh))
        {
            return;
        }

        var issued = await RefreshAsync(refresh, ct);
        if (issued is null)
        {
            ClearCookies(http);
            return;
        }

        WriteCookies(http, issued);
        http.Items[AuthCookies.AccessItem] = issued.AccessToken;
    }

    public void WriteCookies(HttpContext http, AuthResponse auth)
    {
        http.Response.Cookies.Append(AuthCookies.Access, auth.AccessToken, Cookie(http, auth.AccessExpiresAt));
        http.Response.Cookies.Append(AuthCookies.Refresh, auth.RefreshToken, Cookie(http, auth.RefreshExpiresAt));
    }

    public void ClearCookies(HttpContext http)
    {
        http.Response.Cookies.Delete(AuthCookies.Access, Cookie(http, DateTimeOffset.UtcNow));
        http.Response.Cookies.Delete(AuthCookies.Refresh, Cookie(http, DateTimeOffset.UtcNow));
    }

    public async Task<AuthUserDto?> GetUserAsync(string userId)
    {
        var user = await users.FindByIdAsync(userId);
        return user is null ? null : ToDto(user, await users.HasPasswordAsync(user));
    }

    public async Task<bool> NeedsOnboardingAsync(string userId)
    {
        var user = await users.FindByIdAsync(userId);
        return user is not null && !user.OnboardingCompleted;
    }

    public async Task<OnboardingProfileDto?> GetOnboardingProfileAsync(string userId)
    {
        var user = await users.FindByIdAsync(userId);
        return user is null ? null : ToOnboarding(user);
    }

    public async Task<IReadOnlyList<string>> CompleteOnboardingAsync(string userId, OnboardingRequest request)
    {
        var input = new OnboardingInput(
            request.DisplayName,
            request.Language,
            request.Theme,
            request.TimeZoneId,
            request.WeekStartsOn,
            request.WorkdayStart,
            request.WorkdayEnd,
            request.Focus);
        var errors = AuthRules.ValidateOnboarding(input);
        if (errors.Count > 0)
        {
            return errors;
        }

        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return ["Sign in again to change this vault."];
        }

        user.DisplayName = request.DisplayName!.Trim();
        user.Language = request.Language!;
        user.Theme = request.Theme!;
        user.TimeZoneId = request.TimeZoneId!.Trim();
        user.WeekStartsOn = request.WeekStartsOn;
        user.WorkdayStart = request.WorkdayStart!;
        user.WorkdayEnd = request.WorkdayEnd!;
        user.Focus = request.Focus!;
        user.OnboardingCompleted = true;
        var updated = await users.UpdateAsync(user);
        return updated.Succeeded ? [] : updated.Errors.Select(error => error.Description).ToList();
    }

    public async Task<IReadOnlyList<string>> UpdateDisplayNameAsync(string userId, string? displayName) =>
        await UpdateProfileAsync(userId, displayName, null, null, null, null, keepDetails: true);

    public async Task<IReadOnlyList<string>> UpdateProfileAsync(
        string userId,
        string? displayName,
        string? jobTitle,
        string? bio,
        string? city,
        string? clockFormat,
        bool keepDetails = false)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return ["Sign in again to change this vault."];
        }

        var nextClock = keepDetails
            ? AuthRules.NormalizeClock(user.ClockFormat)
            : AuthRules.NormalizeClock(clockFormat);
        var errors = AuthRules.ValidateProfile(
            displayName,
            keepDetails ? user.JobTitle : jobTitle,
            keepDetails ? user.Bio : bio,
            keepDetails ? user.City : city,
            keepDetails ? nextClock : clockFormat);
        if (errors.Count > 0)
        {
            return errors;
        }

        user.DisplayName = displayName!.Trim();
        if (!keepDetails)
        {
            user.JobTitle = (jobTitle ?? "").Trim();
            user.Bio = (bio ?? "").Trim();
            user.City = (city ?? "").Trim();
            user.ClockFormat = nextClock;
        }

        var updated = await users.UpdateAsync(user);
        return updated.Succeeded ? [] : updated.Errors.Select(error => error.Description).ToList();
    }

    public async Task<IReadOnlyList<string>> SetReminderEmailAsync(string userId, bool enabled)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return ["Sign in again to change this vault."];
        }

        user.ReminderEmail = enabled;
        var updated = await users.UpdateAsync(user);
        return updated.Succeeded ? [] : updated.Errors.Select(error => error.Description).ToList();
    }

    public async Task<IReadOnlyList<string>> SetInboxPrefsAsync(string userId, bool email, bool browser)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return ["Sign in again to change this vault."];
        }

        user.InboxEmail = email;
        user.InboxBrowser = browser;
        var updated = await users.UpdateAsync(user);
        return updated.Succeeded ? [] : updated.Errors.Select(error => error.Description).ToList();
    }

    public async Task<IReadOnlyList<string>> ChangePasswordAsync(string userId, string? current, string? next, string? confirm)
    {
        var errors = AuthRules.ValidatePasswordChange(current, next, confirm);
        if (errors.Count > 0)
        {
            return errors;
        }

        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return ["Sign in again to change this vault."];
        }

        if (string.Equals(user.Email, DatabaseSeeder.DemoEmail, StringComparison.OrdinalIgnoreCase))
        {
            return ["The demo password stays fixed."];
        }

        var changed = await users.ChangePasswordAsync(user, current!, next!);
        if (!changed.Succeeded)
        {
            if (changed.Errors.Any(error => error.Code.Contains("PasswordMismatch", StringComparison.OrdinalIgnoreCase)))
            {
                return ["The current password did not match."];
            }

            return changed.Errors.Select(error => error.Description).ToList();
        }

        await users.UpdateSecurityStampAsync(user);
        await RevokeAllAsync(user.Id, CancellationToken.None);
        return [];
    }

    public async Task SignOutEverywhereAsync(string userId, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return;
        }

        await users.UpdateSecurityStampAsync(user);
        await RevokeAllAsync(user.Id, ct);
    }

    public async Task<ApplicationUser?> FindResettableAsync(string email)
    {
        if (!AuthRules.IsEmail(email))
        {
            return null;
        }

        var user = await FindUserAsync(AuthRules.NormalizeEmail(email));
        if (user is null || !user.EmailConfirmed)
        {
            return null;
        }

        if (string.Equals(user.Email, DatabaseSeeder.DemoEmail, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return await users.HasPasswordAsync(user) ? user : null;
    }

    public async Task<IReadOnlyList<string>> ResetPasswordAsync(string userId, string token, string? next, string? confirm)
    {
        var errors = AuthRules.ValidatePasswordReset(next, confirm);
        if (errors.Count > 0)
        {
            return errors;
        }

        var user = await users.FindByIdAsync(userId);
        if (user is null || string.IsNullOrWhiteSpace(token))
        {
            return ["That reset link is invalid or expired."];
        }

        if (string.Equals(user.Email, DatabaseSeeder.DemoEmail, StringComparison.OrdinalIgnoreCase))
        {
            return ["The demo password stays fixed."];
        }

        var reset = await users.ResetPasswordAsync(user, token, next!);
        if (!reset.Succeeded)
        {
            return ["That reset link is invalid or expired."];
        }

        await users.UpdateSecurityStampAsync(user);
        await RevokeAllAsync(user.Id, CancellationToken.None);
        return [];
    }

    public async Task<AuthResponse?> ReissueAsync(string userId, string? refreshToken, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return null;
        }

        await RevokeAsync(refreshToken, ct);
        return await IssueAsync(user, ct);
    }

    private async Task<AuthResponse> IssueAsync(ApplicationUser user, CancellationToken ct, bool persist = true)
    {
        var accessExpires = DateTimeOffset.UtcNow.AddMinutes(_jwt.AccessTokenMinutes);
        var refreshExpires = DateTimeOffset.UtcNow.AddDays(_jwt.RefreshTokenDays);
        var access = await CreateAccessTokenAsync(user, accessExpires);
        var refresh = CreateRefreshToken();

        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = Hash(refresh),
            ExpiresAtUtc = refreshExpires.UtcDateTime
        });
        if (persist)
        {
            await db.SaveChangesAsync(ct);
        }

        return new AuthResponse(access, refresh, accessExpires, refreshExpires, ToDto(user, await users.HasPasswordAsync(user)));
    }

    private async Task<string> CreateAccessTokenAsync(ApplicationUser user, DateTimeOffset expires)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(ClaimTypes.NameIdentifier, user.Id),
            new(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new(ClaimTypes.Email, user.Email ?? string.Empty),
            new(ClaimTypes.Name, user.DisplayName),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("nv-stamp", user.SecurityStamp ?? "")
        };
        foreach (var role in await users.GetRolesAsync(user))
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.Key));
        var token = new JwtSecurityToken(
            _jwt.Issuer,
            _jwt.Audience,
            claims,
            expires: expires.UtcDateTime,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private bool AccessStillValid(string token)
    {
        try
        {
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
            return jwt.ValidTo > DateTime.UtcNow.AddMinutes(1);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private async Task RevokeAllAsync(string userId, CancellationToken ct)
    {
        var active = await db.RefreshTokens
            .Where(x => x.UserId == userId && x.RevokedAtUtc == null)
            .ToListAsync(ct);
        var now = DateTime.UtcNow;
        foreach (var token in active)
        {
            token.RevokedAtUtc = now;
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task<ApplicationUser?> FindUserAsync(string email)
    {
        return await users.FindByEmailAsync(email) ?? await users.FindByNameAsync(email);
    }

    private static bool ShouldSkipRefresh(PathString path) =>
        path.StartsWithSegments("/account") || path.StartsWithSegments("/api/auth");

    private static CookieOptions Cookie(HttpContext http, DateTimeOffset expires) => new()
    {
        HttpOnly = true,
        Secure = http.Request.IsHttps,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        Expires = expires,
        IsEssential = true
    };

    private static AuthUserDto ToDto(ApplicationUser user, bool hasPassword = true) =>
        new(
            user.Id,
            user.Email ?? string.Empty,
            user.DisplayName,
            user.OnboardingCompleted,
            user.JobTitle ?? "",
            user.Bio ?? "",
            user.City ?? "",
            string.IsNullOrWhiteSpace(user.ClockFormat) ? "24h" : user.ClockFormat,
            hasPassword,
            user.ReminderEmail,
            user.InboxEmail,
            user.InboxBrowser);

    private static OnboardingProfileDto ToOnboarding(ApplicationUser user) =>
        new(
            user.DisplayName,
            user.Email ?? string.Empty,
            user.OnboardingCompleted,
            user.TimeZoneId,
            user.WeekStartsOn,
            string.IsNullOrWhiteSpace(user.WorkdayStart) ? "09:00" : user.WorkdayStart,
            string.IsNullOrWhiteSpace(user.WorkdayEnd) ? "17:00" : user.WorkdayEnd,
            string.IsNullOrWhiteSpace(user.Focus) ? "mixed" : user.Focus,
            user.Language,
            user.Theme);

    private static string CreateRefreshToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
