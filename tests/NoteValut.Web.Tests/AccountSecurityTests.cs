using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Identity;
using NoteValut.Web.Auth;
using System.Text;

namespace NoteValut.Web.Tests;

public class AccountSecurityTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public AccountSecurityTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Logout_everywhere_rejects_the_old_access_token()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var before = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        var signedOut = await client.PostAsync("/api/auth/logout-all", null);
        Assert.Equal(HttpStatusCode.NoContent, signedOut.StatusCode);

        var after = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task Password_reset_lets_the_account_sign_in_again()
    {
        var (client, email, userId) = await TestAccounts.RegisterConfirmedAsync(_factory);
        string token;
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByIdAsync(userId);
            Assert.NotNull(user);
            token = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(await users.GeneratePasswordResetTokenAsync(user)));
        }

        var reset = await client.PostAsJsonAsync("/api/auth/reset", new ResetPasswordRequest(userId, token, "NoteValut2!", "NoteValut2!"));
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

        var stale = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, stale.StatusCode);

        var login = await TestAccounts.Client(_factory).PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "NoteValut2!"));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Account_delete_removes_the_user_and_the_vault()
    {
        var (client, email, userId) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var noteId = await TestAccounts.FirstNoteIdAsync(_factory, userId);

        var deleted = await client.PostAsJsonAsync("/api/auth/delete", new DeleteAccountRequest(TestAccounts.Password, email));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await users.FindByIdAsync(userId));
        var db = scope.ServiceProvider.GetRequiredService<NoteValutDbContext>();
        Assert.False(db.Notes.Any(note => note.Id == noteId || note.UserId == userId));
    }

    [Fact]
    public async Task Demo_account_cannot_be_deleted()
    {
        var demo = await TestAccounts.DemoAsync(_factory);
        var deleted = await demo.PostAsJsonAsync("/api/auth/delete", new DeleteAccountRequest(TestAccounts.Password, "hannah.h@example.com"));
        Assert.Equal(HttpStatusCode.BadRequest, deleted.StatusCode);
    }
}
