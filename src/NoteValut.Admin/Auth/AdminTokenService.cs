using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NoteValut.Logs;

namespace NoteValut.Admin.Auth;

public sealed class AdminTokenService(
    AdminDirectory directory,
    AdminDbContext db,
    IAppLogStore logs,
    IOptions<AdminJwtOptions> options)
{
    private readonly AdminJwtOptions _jwt = options.Value;

    public async Task<(string? Token, DateTimeOffset Expires, string? Error)> TryLoginAsync(string email, string password, string ip)
    {
        var user = await directory.FindByEmailAsync(email);
        if (user is null)
        {
            _ = AdminPasswords.Hash(new AdminOperator(), password);
            Audit("Warning", "Admin login failed", null, ip);
            return (null, default, "bad");
        }

        if (user.IsLocked)
        {
            Audit("Warning", "Admin login blocked for locked operator " + user.Email, user.Id, ip);
            return (null, default, "locked");
        }

        if (!AdminPasswords.Verify(user, password))
        {
            user.AccessFailedCount++;
            user.LastFailedUtc = DateTime.UtcNow;
            if (user.AccessFailedCount >= 5)
            {
                user.LockoutEndUtc = DateTime.UtcNow.AddMinutes(15);
                user.AccessFailedCount = 0;
            }

            await db.SaveChangesAsync();
            Audit("Warning", "Admin login failed for " + user.Email, user.Id, ip);
            return (null, default, user.IsLocked ? "locked" : "bad");
        }

        user.AccessFailedCount = 0;
        user.LastFailedUtc = null;
        user.LastLoginUtc = DateTime.UtcNow;
        user.LastLoginIp = ip;
        await db.SaveChangesAsync();

        var expires = DateTimeOffset.UtcNow.AddMinutes(Math.Clamp(_jwt.AccessTokenMinutes, 15, 8 * 60));
        var sessionId = Guid.NewGuid().ToString("N");
        db.Sessions.Add(new AdminSession
        {
            Id = sessionId,
            OperatorId = user.Id,
            CreatedAtUtc = DateTime.UtcNow,
            ExpiresAtUtc = expires.UtcDateTime,
            Ip = ip
        });
        await db.SaveChangesAsync();
        Audit("Information", "Admin login succeeded for " + user.Email, user.Id, ip);
        return (CreateToken(user, sessionId, expires), expires, null);
    }

    public async Task<bool> SessionIsActiveAsync(string? sessionId, string operatorId)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return false;
        }

        var session = await db.Sessions.AsNoTracking().FirstOrDefaultAsync(item => item.Id == sessionId);
        return session is not null
            && session.OperatorId == operatorId
            && session.IsActive;
    }

    public async Task SignOutAsync(HttpContext http)
    {
        var sessionId = http.User.FindFirst(JwtRegisteredClaimNames.Jti)?.Value
            ?? http.User.FindFirst("jti")?.Value
            ?? ReadSessionId(http);
        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            await directory.RevokeSessionAsync(sessionId);
        }

        ClearCookie(http);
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

    private string CreateToken(AdminOperator user, string sessionId, DateTimeOffset expires)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(ClaimTypes.NameIdentifier, user.Id),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Name, user.DisplayName),
            new(ClaimTypes.Role, user.Role),
            new(JwtRegisteredClaimNames.Jti, sessionId),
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

    private string? ReadSessionId(HttpContext http)
    {
        var token = ReadAccessToken(http);
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        try
        {
            return new JwtSecurityTokenHandler().ReadJwtToken(token).Id;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private void Audit(string level, string message, string? userId, string ip)
    {
        logs.Write(new AppLogEntry(0, DateTimeOffset.UtcNow, level, "NoteValut.Admin.Auth", message, null, userId, "/account/login", null, null, "POST", ip));
    }

    private static CookieOptions Cookie(HttpContext http, DateTimeOffset expires) => new()
    {
        HttpOnly = true,
        Secure = http.Request.IsHttps,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        Expires = expires,
        IsEssential = true
    };
}
