using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using NoteValut.Application.Common;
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
}
