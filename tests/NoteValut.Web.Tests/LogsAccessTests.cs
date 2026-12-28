using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Common;
using NoteValut.Logs;
using NoteValut.Web.Auth;

namespace NoteValut.Web.Tests;

public class LogsAccessTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public LogsAccessTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Demo_superadmin_can_open_logs()
    {
        var client = await TestAccounts.DemoAsync(_factory);
        var login = await client.PostAsync("/api/auth/demo", null);
        var auth = await login.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth);

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(auth.AccessToken);
        Assert.Contains(jwt.Claims, claim => claim.Type == ClaimTypes.Role && claim.Value == VaultRoles.SuperAdmin);

        var page = await client.GetAsync("/logs");
        var html = await page.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("nv-logs", html);

        var home = await client.GetStringAsync("/dashboard");
        Assert.Contains("href=\"/logs\"", home);
        Assert.Contains("href=\"/permissions\"", home);
    }

    [Fact]
    public async Task Regular_user_cannot_see_or_open_logs()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var page = await client.GetAsync("/logs");

        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.StartsWith("/403?from=", page.Headers.Location?.OriginalString);

        var home = await client.GetStringAsync("/dashboard");
        Assert.DoesNotContain("href=\"/logs\"", home);

        var settings = await client.GetStringAsync("/settings?area=workspace");
        Assert.DoesNotContain("href=\"/logs\"", settings);
        Assert.DoesNotContain("href=\"/permissions\"", settings);
    }

    [Fact]
    public void Clearing_the_vault_log_removes_system_and_account_entries()
    {
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IAppLogStore>();
        store.Write(new AppLogEntry(0, DateTimeOffset.UtcNow, "Information", "NoteValut.Tests", "account row", null, "user-a", "/notes", 200, 4));
        store.Write(new AppLogEntry(0, DateTimeOffset.UtcNow, "Warning", "NoteValut.Tests", "system row", null, null, "/login", 200, 3));

        var removed = store.Clear(null);

        Assert.True(removed >= 2);
        Assert.DoesNotContain(store.Query(new AppLogQuery(null, null, "account row", null, 20, 0)), entry => entry.Message == "account row");
        Assert.DoesNotContain(store.Query(new AppLogQuery(null, null, "system row", null, 20, 0)), entry => entry.Message == "system row");
    }
}
