using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using NoteValut.Admin.Auth;
using NoteValut.Admin.Components;
using NoteValut.Admin.Desk;
using NoteValut.Admin.Localization;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using NoteValut.Infrastructure;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Identity;
using NoteValut.Logs;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration, runWorkers: false);
builder.Services.AddSingleton<IAlertRecipientSource, AdminAlertRecipientSource>();
builder.Services.AddAppLogs(builder.Configuration.GetConnectionString("Logs") ?? "Data Source=notevalut-logs.db");
builder.Services.AddDbContext<AdminDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Admin") ?? "Data Source=notevalut-admin.db"));
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<AdminLocale>();
builder.Services.AddScoped<ICurrentUser, AdminCurrentUser>();
builder.Services.AddScoped<AdminDirectory>();
builder.Services.AddScoped<AdminTokenService>();
builder.Services.AddScoped<AdminDesk>();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAdminRateLimiting(builder.Configuration);
builder.Services.Configure<AdminJwtOptions>(builder.Configuration.GetSection(AdminJwtOptions.SectionName));

var jwt = builder.Configuration.GetSection(AdminJwtOptions.SectionName).Get<AdminJwtOptions>() ?? new AdminJwtOptions();
if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32)
{
    throw new InvalidOperationException("AdminJwt:Key must be configured and at least 32 characters.");
}

if (!builder.Environment.IsDevelopment()
    && jwt.Key.Contains("change-me", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("AdminJwt:Key must be replaced before running outside Development.");
}

builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = System.Security.Claims.ClaimTypes.Name,
            RoleClaimType = System.Security.Claims.ClaimTypes.Role
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                if (string.IsNullOrWhiteSpace(context.Token))
                {
                    context.Token = AdminTokenService.ReadAccessToken(context.HttpContext);
                }

                return Task.CompletedTask;
            },
            OnTokenValidated = async context =>
            {
                var id = context.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                    ?? context.Principal?.FindFirst("sub")?.Value;
                var stamp = context.Principal?.FindFirst("nva-stamp")?.Value;
                var sessionId = context.Principal?.FindFirst(JwtRegisteredClaimNames.Jti)?.Value
                    ?? context.Principal?.FindFirst("jti")?.Value;
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(stamp))
                {
                    context.Fail("The session is no longer valid.");
                    return;
                }

                var directory = context.HttpContext.RequestServices.GetRequiredService<AdminDirectory>();
                var tokens = context.HttpContext.RequestServices.GetRequiredService<AdminTokenService>();
                var user = await directory.FindByIdAsync(id);
                if (user is null
                    || user.IsLocked
                    || !AdminRoles.IsKnown(user.Role)
                    || !SecretCompare.Equals(user.SecurityStamp, stamp)
                    || !await tokens.SessionIsActiveAsync(sessionId, id))
                {
                    context.Fail("The session is no longer valid.");
                }
            },
            OnChallenge = context =>
            {
                context.HandleResponse();
                var next = context.Request.Path + context.Request.QueryString;
                context.Response.Redirect("/login?from=" + Uri.EscapeDataString(next));
                return Task.CompletedTask;
            }
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestHeaderCount = 64;
    options.Limits.MaxRequestHeadersTotalSize = 32 * 1024;
    options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(30);
    options.Limits.KeepAliveTimeout = TimeSpan.FromMinutes(2);
    options.Limits.Http2.MaxStreamsPerConnection = 100;
    options.Limits.Http2.HeaderTableSize = 4096;
    options.Limits.Http2.MaxFrameSize = 16 * 1024;
    options.AddServerHeader = false;
});
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    foreach (var proxy in (builder.Configuration["ForwardedHeaders:KnownProxies"] ?? "")
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        if (System.Net.IPAddress.TryParse(proxy, out var address))
        {
            options.KnownProxies.Add(address);
        }
    }
});

var app = builder.Build();

if (!string.IsNullOrWhiteSpace(builder.Configuration["ForwardedHeaders:KnownProxies"]))
{
    app.UseForwardedHeaders();
}

await DatabaseSeeder.SeedAsync(app.Services);
await AdminIdentitySeeder.SeedAsync(app.Services);
app.Services.GetRequiredService<IAppLogStore>().Write(new AppLogEntry(
    0,
    DateTimeOffset.UtcNow,
    "Information",
    "NoteValut.Admin",
    "Note-Valut Admin started",
    null,
    null,
    null,
    null,
    null));

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseAdminSecurityHeaders();
app.Use(async (http, next) =>
{
    if ((http.Request.Path.StartsWithSegments("/_blazor") || http.Request.Path.StartsWithSegments("/_framework"))
        && !SameOrigin(http))
    {
        http.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    await next();
});
app.Use(async (http, next) =>
{
    var path = http.Request.Path.Value ?? "";
    if (path.EndsWith(".ts", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".tsx", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".map", StringComparison.OrdinalIgnoreCase))
    {
        http.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    await next();
});
app.UseStaticFiles();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseAppLogs();
app.UseAntiforgery();

app.MapGet("/health", async (NoteValutDbContext db, AdminDbContext admin) =>
{
    var vault = await db.Database.CanConnectAsync();
    var desk = await admin.Database.CanConnectAsync();
    return vault && desk ? Results.Ok(new { status = "ok" }) : Results.Json(new { status = "down" }, statusCode: 503);
}).AllowAnonymous().DisableRateLimiting();

app.MapPost("/account/login", async (HttpContext http, AdminTokenService tokens, [Microsoft.AspNetCore.Mvc.FromForm] string email, [Microsoft.AspNetCore.Mvc.FromForm] string password, [Microsoft.AspNetCore.Mvc.FromForm] string? next) =>
{
    var attempt = await tokens.TryLoginAsync(email ?? "", password ?? "", AdminRateLimiting.ClientKey(http));
    if (attempt.Token is null)
    {
        return Results.Redirect("/login?error=" + Uri.EscapeDataString(attempt.Error ?? "bad"));
    }

    tokens.WriteCookie(http, attempt.Token, attempt.Expires);
    var target = string.IsNullOrWhiteSpace(next) || !next.StartsWith('/') || next.StartsWith("//") ? "/" : next;
    return Results.Redirect(target);
}).AllowAnonymous().RequireRateLimiting(AdminRateLimiting.Auth);

app.MapPost("/account/logout", async (HttpContext http, AdminTokenService tokens) =>
{
    await tokens.SignOutAsync(http);
    return Results.Redirect("/login");
}).RequireAuthorization();

app.MapPost("/account/logout-all", async (HttpContext http, AdminDirectory directory, AdminTokenService tokens, ICurrentUser current) =>
{
    if (current.IsAuthenticated)
    {
        await directory.RevokeAllSessionsAsync(current.UserId);
    }

    tokens.ClearCookie(http);
    return Results.Redirect("/login");
}).RequireAuthorization();

app.MapPost("/account/password", async (
    HttpContext http,
    AdminDirectory directory,
    AdminTokenService tokens,
    ICurrentUser current,
    [Microsoft.AspNetCore.Mvc.FromForm] string currentPassword,
    [Microsoft.AspNetCore.Mvc.FromForm] string nextPassword,
    [Microsoft.AspNetCore.Mvc.FromForm] string confirmPassword) =>
{
    if (!current.IsAuthenticated)
    {
        return Results.Redirect("/login");
    }

    if (!string.Equals(nextPassword, confirmPassword, StringComparison.Ordinal))
    {
        return Results.Redirect("/security?error=confirm");
    }

    try
    {
        await directory.ChangePasswordAsync(current.UserId, currentPassword ?? "", nextPassword ?? "");
    }
    catch (InvalidOperationException)
    {
        return Results.Redirect("/security?error=password");
    }

    tokens.ClearCookie(http);
    return Results.Redirect("/login?error=changed");
}).RequireAuthorization().RequireRateLimiting(AdminRateLimiting.Auth);

app.MapGet("/accounts/{id}/backup.zip", async (string id, AdminDirectory directory, ICurrentUser current, UserManager<ApplicationUser> users, IVaultBackupService backup) =>
{
    if (!current.IsAuthenticated)
    {
        return Results.Redirect("/login?from=" + Uri.EscapeDataString("/accounts/" + id));
    }

    var actor = await directory.FindByIdAsync(current.UserId);
    if (actor is null || actor.IsLocked || !AdminRoles.IsKnown(actor.Role))
    {
        return Results.Redirect("/login?error=bad");
    }

    var target = await users.FindByIdAsync(id);
    if (target is null)
    {
        return Results.NotFound();
    }

    var bytes = await backup.ExportAsync(id);
    var stamp = string.Concat((target.Email ?? id).Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_'));
    return Results.File(bytes, "application/zip", stamp + "-vault.zip");
}).RequireAuthorization();

app.MapGet("/locale/{lang}", (string lang, HttpContext http, string? redirect) =>
{
    var chosen = lang == "en" ? "en" : "sk";
    http.Response.Cookies.Append(AdminCookies.Lang, chosen, new CookieOptions
    {
        Path = "/",
        MaxAge = TimeSpan.FromDays(365),
        SameSite = SameSiteMode.Strict,
        IsEssential = true
    });
    var target = string.IsNullOrWhiteSpace(redirect) || !redirect.StartsWith('/') || redirect.StartsWith("//") ? "/" : redirect;
    return Results.Redirect(target);
}).AllowAnonymous();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

static bool SameOrigin(HttpContext http)
{
    var origin = http.Request.Headers.Origin.ToString();
    if (string.IsNullOrWhiteSpace(origin))
    {
        return true;
    }

    if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri))
    {
        return false;
    }

    return string.Equals(uri.Scheme, http.Request.Scheme, StringComparison.OrdinalIgnoreCase)
        && string.Equals(uri.Authority, http.Request.Host.Value, StringComparison.OrdinalIgnoreCase);
}

public partial class Program;
