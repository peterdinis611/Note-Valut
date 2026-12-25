using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Infrastructure.Identity;
using NoteValut.Web.Auth;

namespace NoteValut.Web.Tests;

public class PermissionsAccessTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public PermissionsAccessTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Regular_user_cannot_open_permissions()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var page = await client.GetAsync("/permissions");

        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.StartsWith("/403?from=", page.Headers.Location?.OriginalString);

        var home = await client.GetStringAsync("/dashboard");
        Assert.DoesNotContain("href=\"/permissions\"", home);

        var api = await client.GetAsync("/api/permissions");
        Assert.Equal(HttpStatusCode.Forbidden, api.StatusCode);
    }

    [Fact]
    public async Task Superadmin_can_open_permissions_and_grant_admin()
    {
        var demo = await TestAccounts.DemoAsync(_factory);
        var page = await demo.GetAsync("/permissions");
        var html = await page.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("nv-access", html);

        var home = await demo.GetStringAsync("/dashboard");
        Assert.Contains("href=\"/permissions\"", home);

        var (member, email, userId) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var grant = await demo.PutAsJsonAsync($"/api/permissions/accounts/{userId}/roles", new SetAccountRoleRequest(VaultRoles.Admin, true));
        Assert.Equal(HttpStatusCode.NoContent, grant.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByIdAsync(userId);
            Assert.NotNull(user);
            Assert.True(await users.IsInRoleAsync(user, VaultRoles.Admin));
        }

        var login = await member.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, TestAccounts.Password));
        login.EnsureSuccessStatusCode();

        var opened = await member.GetAsync("/permissions");
        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);

        var revoke = await demo.PutAsJsonAsync($"/api/permissions/accounts/{userId}/roles", new SetAccountRoleRequest(VaultRoles.Admin, false));
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
    }

    [Fact]
    public async Task Closing_notes_for_users_blocks_the_page()
    {
        var demo = await TestAccounts.DemoAsync(_factory);
        var (member, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);

        var closed = await demo.PutAsJsonAsync("/api/permissions/pages", new SetPageGrantRequest(VaultPages.Notes, VaultRoles.User, false));
        Assert.Equal(HttpStatusCode.NoContent, closed.StatusCode);

        try
        {
            var page = await member.GetAsync("/notes");
            Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
            Assert.StartsWith("/403?from=", page.Headers.Location?.OriginalString);

            var stillOpen = await demo.GetAsync("/notes");
            Assert.Equal(HttpStatusCode.OK, stillOpen.StatusCode);
        }
        finally
        {
            var opened = await demo.PutAsJsonAsync("/api/permissions/pages", new SetPageGrantRequest(VaultPages.Notes, VaultRoles.User, true));
            opened.EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task Last_superadmin_cannot_drop_the_role()
    {
        var demo = await TestAccounts.DemoAsync(_factory);
        string demoId;
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByEmailAsync(NoteValut.Infrastructure.Data.DatabaseSeeder.DemoEmail);
            Assert.NotNull(user);
            demoId = user.Id;
        }

        var response = await demo.PutAsJsonAsync($"/api/permissions/accounts/{demoId}/roles", new SetAccountRoleRequest(VaultRoles.SuperAdmin, false));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Admin_can_add_a_custom_permission_and_open_a_closed_page()
    {
        var demo = await TestAccounts.DemoAsync(_factory);
        var page = await demo.GetAsync("/permissions");
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("nv-access-create", html);

        var created = await demo.PostAsJsonAsync("/api/permissions/roles", new CreateCustomRoleRequest("Editor"));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);

        var (member, _, userId) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var closed = await demo.PutAsJsonAsync("/api/permissions/pages", new SetPageGrantRequest(VaultPages.Notes, VaultRoles.User, false));
        Assert.Equal(HttpStatusCode.NoContent, closed.StatusCode);

        try
        {
            var blocked = await member.GetAsync("/notes");
            Assert.Equal(HttpStatusCode.Redirect, blocked.StatusCode);

            var opened = await demo.PutAsJsonAsync("/api/permissions/pages", new SetPageGrantRequest(VaultPages.Notes, "Editor", true));
            Assert.Equal(HttpStatusCode.NoContent, opened.StatusCode);

            var assigned = await demo.PutAsJsonAsync($"/api/permissions/accounts/{userId}/roles", new SetAccountRoleRequest("Editor", true));
            Assert.Equal(HttpStatusCode.NoContent, assigned.StatusCode);

            var notes = await member.GetAsync("/notes");
            Assert.Equal(HttpStatusCode.OK, notes.StatusCode);
        }
        finally
        {
            await demo.DeleteAsync("/api/permissions/roles/Editor");
            var restored = await demo.PutAsJsonAsync("/api/permissions/pages", new SetPageGrantRequest(VaultPages.Notes, VaultRoles.User, true));
            restored.EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task Regular_user_cannot_create_a_custom_permission()
    {
        var (member, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var created = await member.PostAsJsonAsync("/api/permissions/roles", new CreateCustomRoleRequest("Editor"));
        Assert.Equal(HttpStatusCode.Forbidden, created.StatusCode);
    }
}
