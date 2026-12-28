using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using NoteValut.Infrastructure;
using NoteValut.Infrastructure.Data;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using NoteValut.Logs;
using NoteValut.Web;
using NoteValut.Web.Api;
using NoteValut.Web.Auth;
using NoteValut.Web.Components;
using NoteValut.Web.Localization;
using BlazorBlueprint.Components;
using NoteValut.Web.Seo;
using NoteValut.Web.Security;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.ResponseCompression;
using System.IO.Compression;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddAppLogs(builder.Configuration.GetConnectionString("Logs") ?? "Data Source=notevalut-logs.db");
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<Locale>();
builder.Services.AddScoped<CircuitHandler, CultureCircuitHandler>();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<JwtTokenService>();
builder.Services.AddScoped<UserClock>();
builder.Services.AddScoped<VaultPulse>();
builder.Services.AddScoped<AccountMailer>();
builder.Services.AddCascadingAuthenticationState();
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
builder.Services.Configure<EntraOptions>(builder.Configuration.GetSection(EntraOptions.SectionName));

var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32)
{
    throw new InvalidOperationException("Jwt:Key must be configured and at least 32 characters.");
}

if (!builder.Environment.IsDevelopment()
    && jwt.Key.Contains("change-me", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("Jwt:Key must be replaced before running outside Development.");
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
                    context.Token = AuthEndpoints.ReadAccessToken(context.HttpContext);
                }
                return Task.CompletedTask;
            },
            OnTokenValidated = async context =>
            {
                var id = context.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                    ?? context.Principal?.FindFirst("sub")?.Value;
                var stamp = context.Principal?.FindFirst("nv-stamp")?.Value;
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(stamp))
                {
                    context.Fail("The session is no longer valid.");
                    return;
                }

                var users = context.HttpContext.RequestServices.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<NoteValut.Infrastructure.Identity.ApplicationUser>>();
                var user = await users.FindByIdAsync(id);
                if (user is null
                    || !user.EmailConfirmed
                    || !SecretCompare.Equals(user.SecurityStamp, stamp))
                {
                    context.Fail("The session is no longer valid.");
                }
            },
            OnChallenge = context =>
            {
                if (context.Request.Path.StartsWithSegments("/api"))
                {
                    return Task.CompletedTask;
                }

                context.HandleResponse();
                var next = context.Request.Path + context.Request.QueryString;
                context.Response.Redirect("/401?from=" + Uri.EscapeDataString(next));
                return Task.CompletedTask;
            },
            OnForbidden = context =>
            {
                if (!context.Request.Path.StartsWithSegments("/api"))
                {
                    var next = context.Request.Path + context.Request.QueryString;
                    context.Response.Redirect("/403?from=" + Uri.EscapeDataString(next));
                }

                return Task.CompletedTask;
            }
        };
    })
    .AddNoteValutEntra(builder.Configuration);
builder.Services.AddAuthorization();

builder.Services.Configure<HubOptions>(options =>
{
    options.MaximumReceiveMessageSize = 16 * 1024 * 1024;
});
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = 16 * 1024 * 1024;
});
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 16 * 1024 * 1024;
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
builder.Services.AddNoteValutRateLimiting(builder.Configuration);
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(
    [
        "application/javascript",
        "text/javascript",
        "image/svg+xml",
        "application/json",
        "application/wasm"
    ]);
});
builder.Services.Configure<GzipCompressionProviderOptions>(options => options.Level = CompressionLevel.Optimal);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddBlazorBlueprintComponents(configureTheme: options =>
{
    options.PersistToLocalStorage = false;
    options.DetectSystemPreference = false;
    options.DefaultRadius = 0.25;
});

var app = builder.Build();

if (!string.IsNullOrWhiteSpace(builder.Configuration["ForwardedHeaders:KnownProxies"]))
{
    app.UseForwardedHeaders();
}

app.UseResponseCompression();
await DatabaseSeeder.SeedAsync(app.Services);
app.Services.GetRequiredService<IAppLogStore>().Write(new AppLogEntry(
    0,
    DateTimeOffset.UtcNow,
    "Information",
    "NoteValut.Logs",
    "Note-Valut started",
    null,
    null,
    null,
    null,
    null));

app.UseExceptionHandler("/Error", createScopeForErrors: true);
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.Use(async (http, next) =>
{
    try
    {
        await next();
    }
    catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested)
    {
        throw;
    }
    catch (Exception ex) when (http.Request.Path.StartsWithSegments("/api"))
    {
        if (http.Response.HasStarted)
        {
            throw;
        }

        var (status, message, errors) = NoteValut.Web.Api.ApiErrors.Map(ex);
        if (status >= StatusCodes.Status500InternalServerError)
        {
            app.Logger.LogError(ex, "API request failed for {Path}", http.Request.Path.Value);
        }

        http.Response.Clear();
        http.Response.StatusCode = status;
        await http.Response.WriteAsJsonAsync(new { error = message, errors });
    }
});
app.Use(async (http, next) =>
{
    await next(http);

    var status = http.Response.StatusCode;
    var statusPath = status switch
    {
        StatusCodes.Status401Unauthorized => "/401",
        StatusCodes.Status403Forbidden => "/403",
        StatusCodes.Status404NotFound => "/not-found",
        StatusCodes.Status500InternalServerError => "/500",
        _ => null
    };

    if (statusPath is null
        || http.Request.Path.StartsWithSegments("/api")
        || http.Request.Path.StartsWithSegments("/401")
        || http.Request.Path.StartsWithSegments("/403")
        || http.Request.Path.StartsWithSegments("/500")
        || http.Request.Path.StartsWithSegments("/Error")
        || http.Request.Path.StartsWithSegments("/not-found")
        || http.Response.HasStarted
        || http.Response.ContentLength is > 0
        || !string.IsNullOrEmpty(http.Response.ContentType))
    {
        return;
    }

    var originalPath = http.Request.Path;
    var originalQuery = http.Request.QueryString;
    var originalPathBase = http.Request.PathBase;
    var originalServices = http.RequestServices;
    await using var scope = originalServices.CreateAsyncScope();

    http.Features.Set<IStatusCodeReExecuteFeature>(new StatusCodeReExecuteFeature
    {
        OriginalPathBase = originalPathBase.Value ?? string.Empty,
        OriginalPath = originalPath.Value ?? "/",
        OriginalQueryString = originalQuery.Value
    });
    http.RequestServices = scope.ServiceProvider;
    http.SetEndpoint(null);
    http.Response.Clear();
    http.Response.StatusCode = status;
    http.Request.PathBase = PathString.Empty;
    http.Request.Path = statusPath;
    http.Request.QueryString = QueryString.Empty;

    try
    {
        await next(http);
        if (!http.Response.HasStarted)
        {
            http.Response.StatusCode = status;
        }
    }
    finally
    {
        http.RequestServices = originalServices;
        http.Request.PathBase = originalPathBase;
        http.Request.Path = originalPath;
        http.Request.QueryString = originalQuery;
    }
});
if (HasHttpsEndpoint(app))
{
    app.UseHttpsRedirection();
}
app.UseNoteValutSecurityHeaders();
app.Use(async (http, next) =>
{
    if (IsBlazorEndpoint(http.Request.Path) && !SameOrigin(http))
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
app.UseRateLimiter();
app.Use(async (http, next) =>
{
    var lang = LocaleCookie.Read(http);
    var culture = LocaleCookie.Culture(lang);
    System.Globalization.CultureInfo.CurrentCulture = culture;
    System.Globalization.CultureInfo.CurrentUICulture = culture;
    await next();
});
app.MapMethods("/locale/{lang}", ["GET", "HEAD"], (string lang, string? redirect, HttpContext http) =>
{
    var chosen = lang == "sk" ? "sk" : "en";
    LocaleCookie.Write(http.Response, chosen);
    var target = string.IsNullOrWhiteSpace(redirect) || !redirect.StartsWith('/') || redirect.StartsWith("//") ? "/" : redirect;
    http.Response.Cookies.Append("nv-lang-sync", chosen, new CookieOptions
    {
        Path = "/",
        MaxAge = TimeSpan.FromMinutes(5),
        SameSite = SameSiteMode.Lax,
        IsEssential = true,
        HttpOnly = false
    });
    return Results.Redirect(target);
});
app.MapGet("/i18n.js", (HttpContext http) =>
{
    var lang = LocaleCookie.Read(http);
    return Results.Content(Locale.ScriptBody(lang), "text/javascript; charset=utf-8");
});
app.Use(async (http, next) =>
{
    var tokens = http.RequestServices.GetRequiredService<JwtTokenService>();
    await tokens.TryRefreshIfNeededAsync(http);
    await next();
});
app.UseAuthentication();
app.UseAuthorization();
app.UsePageAccess();
app.UseAppLogs();
app.UseAntiforgery();

app.MapAuthEndpoints();
app.MapPermissionsApi();
app.MapVaultShareApi();
app.MapPlannerApi();
app.MapTripApi();
app.MapDatabaseApi();
app.MapDiagramApi();
app.MapTicketApi();
app.MapTemplateApi();
app.MapFileApi();
app.MapShareApi();
app.MapGoogleCalendarApi();
app.MapJiraApi();
app.MapClockifyApi();
app.MapAiApi();
app.Map("/api/{**slug}", () => Results.NotFound());
app.MapStaticAssets();
app.MapSeoEndpoints();
app.MapGet("/health", async (NoteValutDbContext db) =>
{
    var ok = await db.Database.CanConnectAsync();
    return ok
        ? Results.Ok(new { status = "ok" })
        : Results.Json(new { status = "down" }, statusCode: StatusCodes.Status503ServiceUnavailable);
}).AllowAnonymous().DisableRateLimiting();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

if (app.Environment.IsDevelopment())
{
    app.MapGet("/dev/email-preview", (HttpContext http) =>
    {
        var lang = NoteValut.Web.Localization.LocaleCookie.Read(http);
        var html = NoteValut.Web.Auth.AccountEmailTemplate.Confirmation(
            lang,
            lang == "sk" ? "Hana" : "Hannah",
            "http://localhost:5269/account/confirm-email?userId=preview&token=preview");
        return Results.Content(html, "text/html; charset=utf-8");
    });
}

app.Run();

static bool HasHttpsEndpoint(WebApplication app)
{
    if (app.Urls.Any(url => url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
    {
        return true;
    }

    var configured = app.Configuration["ASPNETCORE_URLS"] ?? app.Configuration["urls"] ?? "";
    if (configured.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Any(url => url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
    {
        return true;
    }

    if (!string.IsNullOrWhiteSpace(app.Configuration["HTTPS_PORT"])
        || !string.IsNullOrWhiteSpace(app.Configuration["ASPNETCORE_HTTPS_PORT"]))
    {
        return true;
    }

    return app.Configuration.GetSection("Kestrel:Endpoints").GetChildren()
        .Any(endpoint => (endpoint["Url"] ?? "").StartsWith("https://", StringComparison.OrdinalIgnoreCase));
}

static bool IsBlazorEndpoint(PathString path) =>
    path.StartsWithSegments("/_blazor") || path.StartsWithSegments("/_framework");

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
