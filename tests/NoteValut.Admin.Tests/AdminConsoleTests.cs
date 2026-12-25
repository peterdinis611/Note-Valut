using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Common;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Identity;

namespace NoteValut.Admin.Tests;

public sealed class AdminConsoleTests : IClassFixture<AdminAppFactory>
{
    private readonly AdminAppFactory _factory;

    public AdminConsoleTests(AdminAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Health_reports_ok()
    {
        var client = Client();
        var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
    }

    [Fact]
    public async Task Signed_out_overview_asks_for_login()
    {
        var client = Client();
        var response = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/login?from=", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Login_without_antiforgery_is_rejected()
    {
        var client = Client();
        var login = await client.PostAsync("/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["email"] = "desk@localhost",
            ["password"] = "NoteValutAdmin1!",
            ["next"] = "/"
        }));
        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
    }

    [Fact]
    public async Task Vault_accounts_cannot_open_admin()
    {
        await CreateUserAsync("plain-admin-check@example.com", "NoteValut1!", VaultRoles.User);
        var client = Client();

        var plain = await LoginAsync(client, "plain-admin-check@example.com", "NoteValut1!");
        Assert.Equal(HttpStatusCode.Redirect, plain.StatusCode);
        Assert.Contains("error=bad", plain.Headers.Location?.OriginalString);

        var demo = await LoginAsync(client, DatabaseSeeder.DemoEmail, DatabaseSeeder.DemoPassword);
        Assert.Equal(HttpStatusCode.Redirect, demo.StatusCode);
        Assert.Contains("error=bad", demo.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Desk_operator_can_open_the_console()
    {
        var client = Client();
        var login = await LoginAsync(client, "desk@localhost", "NoteValutAdmin1!");
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal("/", login.Headers.Location?.OriginalString);

        foreach (var path in new[] { "/", "/accounts", "/vaults", "/shares", "/access", "/invites", "/security", "/integrations", "/logs", "/system", "/operators" })
        {
            var page = await client.GetAsync(path);
            var html = await page.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            Assert.Contains("Note-Valut Admin", html);
        }
    }

    [Fact]
    public async Task Logout_revokes_the_desk_session()
    {
        var client = Client();
        var login = await LoginAsync(client, "desk@localhost", "NoteValutAdmin1!");
        Assert.Equal("/", login.Headers.Location?.OriginalString);

        var home = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);

        var token = await AntiforgeryAsync(client, "/");
        var logout = await client.PostAsync("/account/logout", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);

        var after = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, after.StatusCode);
    }

    private HttpClient Client() => _factory.CreateClient(new() { AllowAutoRedirect = false });

    private static async Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password)
    {
        var token = await AntiforgeryAsync(client, "/login");
        return await client.PostAsync("/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["email"] = email,
            ["password"] = password,
            ["next"] = "/",
            ["__RequestVerificationToken"] = token
        }));
    }

    private static async Task<string> AntiforgeryAsync(HttpClient client, string path)
    {
        var page = await client.GetAsync(path);
        var html = await page.Content.ReadAsStringAsync();
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"|value=\"([^\"]+)\"[^>]*name=\"__RequestVerificationToken\"");
        Assert.True(match.Success, "The antiforgery token was missing.");
        return match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
    }

    private async Task CreateUserAsync(string email, string password, string role)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        if (await users.FindByEmailAsync(email) is not null)
        {
            return;
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            DisplayName = "Plain",
            OnboardingCompleted = true
        };
        var created = await users.CreateAsync(user, password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(error => error.Description)));
        await users.AddToRoleAsync(user, role);
    }
}
