using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace NoteValut.Admin.Auth;

public sealed class AdminTokenService(
    AdminDirectory directory,
    AdminDbContext db,
    IOptions<AdminJwtOptions> options)
{
    private readonly AdminJwtOptions _jwt = options.Value;

    public async Task<(string? Token, DateTimeOffset Expires, string? Error)> TryLoginAsync(string email, string password)
    {
        var user = await directory.FindByEmailAsync(email);
        if (user is null)
        {
            _ = AdminPasswords.Hash(new AdminOperator(), password);
            return (null, default, "bad");
        }

        if (user.IsLocked)
        {
            return (null, default, "locked");
        }

        if (!AdminPasswords.Verify(user, password))
        {
            user.AccessFailedCount++;
            if (user.AccessFailedCount >= 5)
            {
                user.LockoutEndUtc = DateTime.UtcNow.AddMinutes(15);
                user.AccessFailedCount = 0;
            }

            await db.SaveChangesAsync();
            return (null, default, user.IsLocked ? "locked" : "bad");
        }

        user.AccessFailedCount = 0;
        user.LockoutEndUtc = null;
        await db.SaveChangesAsync();

        var expires = DateTimeOffset.UtcNow.AddMinutes(Math.Clamp(_jwt.AccessTokenMinutes, 15, 24 * 60));
        return (CreateToken(user, expires), expires, null);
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

    private string CreateToken(AdminOperator user, DateTimeOffset expires)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(ClaimTypes.NameIdentifier, user.Id),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Name, user.DisplayName),
            new(ClaimTypes.Role, user.Role),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("nva-stamp", user.SecurityStamp)
        };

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
