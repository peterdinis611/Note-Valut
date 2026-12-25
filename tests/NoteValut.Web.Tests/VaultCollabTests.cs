using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Web.Auth;

namespace NoteValut.Web.Tests;

public class VaultCollabTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public VaultCollabTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Admin_can_rename_a_custom_permission()
    {
        var demo = await TestAccounts.DemoAsync(_factory);
        var created = await demo.PostAsJsonAsync("/api/permissions/roles", new CreateCustomRoleRequest("Scribe"));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);

        try
        {
            var renamed = await demo.PutAsJsonAsync("/api/permissions/roles/Scribe", new RenameCustomRoleRequest("Writer"));
            Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);

            var board = await demo.GetFromJsonAsync<AccessBoardDto>("/api/permissions");
            Assert.Contains("Writer", board!.CustomRoles);
            Assert.DoesNotContain("Scribe", board.CustomRoles);
        }
        finally
        {
            await demo.DeleteAsync("/api/permissions/roles/Writer");
            await demo.DeleteAsync("/api/permissions/roles/Scribe");
        }
    }

    [Fact]
    public async Task Invite_lets_a_new_account_receive_the_role()
    {
        var demo = await TestAccounts.DemoAsync(_factory);
        var createdRole = await demo.PostAsJsonAsync("/api/permissions/roles", new CreateCustomRoleRequest("Guest"));
        Assert.Equal(HttpStatusCode.OK, createdRole.StatusCode);
        var email = $"invite-{Guid.NewGuid():N}@example.com";

        try
        {
            var invited = await demo.PostAsJsonAsync("/api/permissions/invites", new InviteAccountRequest(email, "Guest"));
            Assert.Equal(HttpStatusCode.OK, invited.StatusCode);

            string token;
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NoteValut.Infrastructure.Data.NoteValutDbContext>();
                token = db.AccountInvites.Single(invite => invite.Email == email).Token;
            }

            var page = await TestAccounts.Client(_factory).GetAsync($"/register?invite={Uri.EscapeDataString(token)}");
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            Assert.Contains(email, await page.Content.ReadAsStringAsync());

            var client = TestAccounts.Client(_factory);
            var registered = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, TestAccounts.Password, "Guest"));
            Assert.Equal(HttpStatusCode.Accepted, registered.StatusCode);

            using (var scope = _factory.Services.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<NoteValut.Infrastructure.Identity.ApplicationUser>>();
                var user = await users.FindByEmailAsync(email);
                Assert.NotNull(user);
                var invites = scope.ServiceProvider.GetRequiredService<IAccountInviteService>();
                await invites.AcceptAsync(token, user.Id, email);
                Assert.True((await users.FindByEmailAsync(email))!.EmailConfirmed);
                Assert.True(await users.IsInRoleAsync(user, "Guest"));
            }
        }
        finally
        {
            await demo.DeleteAsync("/api/permissions/roles/Guest");
        }
    }

    [Fact]
    public async Task Shared_note_opens_for_the_role_and_stays_closed_otherwise()
    {
        var demo = await TestAccounts.DemoAsync(_factory);
        var (owner, _, ownerId) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var (guest, _, guestId) = await TestAccounts.RegisterConfirmedAsync(_factory);
        Guid noteId;
        using (var scope = _factory.Services.CreateScope())
        {
            var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
            noteId = (await notes.CreateAsync(ownerId, new CreateNoteRequest("Shared brief", null, Content: "<p>Hello team</p>"))).Id;
            var shares = scope.ServiceProvider.GetRequiredService<IContentShareService>();
            await shares.SetGrantAsync(ownerId, ContentKinds.Note, noteId, VaultRoles.User, false, true);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var shares = scope.ServiceProvider.GetRequiredService<IContentShareService>();
            var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
            var access = await shares.OpenAsync(guestId, ContentKinds.Note, noteId);
            Assert.NotNull(access);
            Assert.Equal(ownerId, access.OwnerId);
            Assert.False(access.CanEdit);
            var opened = await notes.GetAsync(access.OwnerId, noteId);
            Assert.Equal("Shared brief", opened!.Title);
        }

        var guestPage = await guest.GetAsync($"/notes/{noteId}");
        Assert.Equal(HttpStatusCode.OK, guestPage.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var shares = scope.ServiceProvider.GetRequiredService<IContentShareService>();
            await shares.SetGrantAsync(ownerId, ContentKinds.Note, noteId, VaultRoles.User, false, false);
            var access = await shares.OpenAsync(guestId, ContentKinds.Note, noteId);
            Assert.Null(access);
        }

        var ownerPage = await owner.GetAsync($"/notes/{noteId}");
        Assert.Equal(HttpStatusCode.OK, ownerPage.StatusCode);
    }

    [Fact]
    public async Task Vault_backup_round_trip_restores_a_page()
    {
        var (client, _, userId) = await TestAccounts.RegisterConfirmedAsync(_factory);
        using (var scope = _factory.Services.CreateScope())
        {
            var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
            await notes.CreateAsync(userId, new CreateNoteRequest("Backup page", null, Content: "<p>Keep me</p>"));
        }

        var zip = await client.GetAsync("/api/vault/backup.zip");
        Assert.Equal(HttpStatusCode.OK, zip.StatusCode);
        var bytes = await zip.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 20);

        using (var scope = _factory.Services.CreateScope())
        {
            var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
            var listed = await notes.ListAsync(userId, new NoteQuery { Limit = 80 });
            foreach (var note in listed)
            {
                await notes.DeleteAsync(userId, note.Id);
            }
        }

        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        form.Add(file, "file", "note-valut-backup.zip");
        var restored = await client.PostAsync("/api/vault/backup", form);
        Assert.Equal(HttpStatusCode.NoContent, restored.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
            var listed = await notes.ListAsync(userId, new NoteQuery { Limit = 80, Search = "Backup page" });
            Assert.Contains(listed, note => note.Title == "Backup page");
        }
    }
}
