using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using NoteValut.Admin.Auth;
using NoteValut.Admin.Components;
using NoteValut.Admin.Desk;
using NoteValut.Admin.Localization;
using NoteValut.Application.Abstractions;
using NoteValut.Infrastructure;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Identity;
using NoteValut.Logs;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration, runWorkers: false);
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
            ClockSkew = TimeSpan.FromMinutes(1),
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
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(stamp))
                {
                    context.Fail("The session is no longer valid.");
                    return;
                }

                var directory = context.HttpContext.RequestServices.GetRequiredService<AdminDirectory>();
                var user = await directory.FindByIdAsync(id);
                if (user is null
                    || user.IsLocked
                    || !AdminRoles.IsKnown(user.Role)
                    || !string.Equals(user.SecurityStamp, stamp, StringComparison.Ordinal))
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

var app = builder.Build();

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

app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapGet("/health", async (NoteValutDbContext db, AdminDbContext admin) =>
{
    var vault = await db.Database.CanConnectAsync();
    var desk = await admin.Database.CanConnectAsync();
    return vault && desk ? Results.Ok(new { status = "ok" }) : Results.Json(new { status = "down" }, statusCode: 503);
}).AllowAnonymous();

app.MapPost("/account/login", async (HttpContext http, AdminTokenService tokens, [Microsoft.AspNetCore.Mvc.FromForm] string email, [Microsoft.AspNetCore.Mvc.FromForm] string password, [Microsoft.AspNetCore.Mvc.FromForm] string? next) =>
{
    var attempt = await tokens.TryLoginAsync(email ?? "", password ?? "");
    if (attempt.Token is null)
    {
        return Results.Redirect("/login?error=" + Uri.EscapeDataString(attempt.Error ?? "bad"));
    }

    tokens.WriteCookie(http, attempt.Token, attempt.Expires);
    var target = string.IsNullOrWhiteSpace(next) || !next.StartsWith('/') || next.StartsWith("//") ? "/" : next;
    return Results.Redirect(target);
}).AllowAnonymous().DisableAntiforgery();

app.MapPost("/account/logout", (HttpContext http, AdminTokenService tokens) =>
{
    tokens.ClearCookie(http);
    return Results.Redirect("/login");
}).DisableAntiforgery();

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
        SameSite = SameSiteMode.Lax,
        IsEssential = true
    });
    var target = string.IsNullOrWhiteSpace(redirect) || !redirect.StartsWith('/') || redirect.StartsWith("//") ? "/" : redirect;
    return Results.Redirect(target);
}).AllowAnonymous();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

public partial class Program;
