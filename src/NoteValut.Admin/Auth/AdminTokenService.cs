using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NoteValut.Application.Common;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Identity;

namespace NoteValut.Admin.Auth;

public sealed class AdminTokenService(
    UserManager<ApplicationUser> users,
    IOptions<AdminJwtOptions> options)
{
    private readonly AdminJwtOptions _jwt = options.Value;

    public async Task<(string? Token, DateTimeOffset Expires, string? Error)> TryLoginAsync(string email, string password)
    {
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is null)
        {
            _ = users.PasswordHasher.HashPassword(new ApplicationUser(), password);
            return (null, default, "bad");
        }

        var demo = string.Equals(user.Email, DatabaseSeeder.DemoEmail, StringComparison.OrdinalIgnoreCase);
        if (!demo && await users.IsLockedOutAsync(user))
        {
            return (null, default, "locked");
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            if (!demo)
            {
                await users.AccessFailedAsync(user);
            }

            return (null, default, "bad");
        }

        if (!demo)
        {
            await users.ResetAccessFailedCountAsync(user);
        }

        if (!user.EmailConfirmed)
        {
            return (null, default, "confirm");
        }

        var roles = await users.GetRolesAsync(user);
        if (!VaultRoles.CanManageAccess(roles))
        {
            return (null, default, "role");
        }

        var expires = DateTimeOffset.UtcNow.AddMinutes(Math.Clamp(_jwt.AccessTokenMinutes, 15, 24 * 60));
        return (await CreateTokenAsync(user, roles, expires), expires, null);
    }

    public void WriteCookie(HttpContext http, string token, DateTimeOffset expires)
    {
        http.Response.Cookies.Append(AdminCookies.Access, token, Cookie(http, expires));
    }

    public void ClearCookie(HttpContext http)
    {
        http.Response.Cookies.Delete(AdminCookies.Access, Cookie(http, DateTimeOffset.UtcNow));
    }

    public static string? ReadAccessToken(HttpContext http) =>
        http.Request.Cookies.TryGetValue(AdminCookies.Access, out var token) ? token : null;

    private async Task<string> CreateTokenAsync(ApplicationUser user, IList<string> roles, DateTimeOffset expires)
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
        foreach (var role in roles)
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

    private static CookieOptions Cookie(HttpContext http, DateTimeOffset expires) => new()
    {
        HttpOnly = true,
        Secure = http.Request.IsHttps,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        Expires = expires,
        IsEssential = true
    };
}
