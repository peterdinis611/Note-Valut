using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NoteValut.Application.Dtos;
using NoteValut.Infrastructure.Email;

namespace NoteValut.Web.Tests;

public class ShareApiTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public ShareApiTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Readonly_link_opens_without_login_and_stops_after_revoke()
    {
        var (client, _, userId) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var noteId = await TestAccounts.FirstNoteIdAsync(_factory, userId);

        var published = await client.PostAsync($"/api/notes/{noteId}/share", null);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        var share = await published.Content.ReadFromJsonAsync<NoteShareDto>();
        Assert.False(string.IsNullOrWhiteSpace(share?.Token));

        var guest = TestAccounts.Client(_factory);
        var page = await guest.GetAsync($"/read/{share!.Token}");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.DoesNotContain("/login", page.Headers.Location?.ToString() ?? "");

        var revoked = await client.DeleteAsync($"/api/notes/{noteId}/share");
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var shares = scope.ServiceProvider.GetRequiredService<NoteValut.Application.Abstractions.INoteShareService>();
        Assert.Null(await shares.ReadAsync(share.Token));
    }

    [Fact]
    public async Task Shared_file_is_readable_only_through_the_link()
    {
        var (client, _, userId) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var noteId = await TestAccounts.FirstNoteIdAsync(_factory, userId);

        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent("shared note"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        form.Add(file, "file", "share.txt");
        var uploaded = await client.PostAsync($"/api/notes/{noteId}/files", form);
        uploaded.EnsureSuccessStatusCode();
        var saved = await uploaded.Content.ReadFromJsonAsync<NoteFileDto>();

        var published = await client.PostAsync($"/api/notes/{noteId}/share", null);
        var share = await published.Content.ReadFromJsonAsync<NoteShareDto>();

        var guest = TestAccounts.Client(_factory);
        var open = await guest.GetAsync($"/read/{share!.Token}/files/{saved!.Id}?download=true");
        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
        Assert.Equal("shared note", await open.Content.ReadAsStringAsync());

        var privateFile = await guest.GetAsync($"/api/files/{saved.Id}");
        Assert.Equal(HttpStatusCode.Unauthorized, privateFile.StatusCode);

        var other = await guest.GetAsync($"/read/{share.Token}/files/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
    }

    [Fact]
    public async Task Sending_a_pdf_writes_an_email_with_the_attachment()
    {
        var (client, _, userId) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var noteId = await TestAccounts.FirstNoteIdAsync(_factory, userId);

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("reader@example.com"), "email");
        form.Add(new StringContent("Tester"), "sender");
        form.Add(new StringContent("en"), "language");
        var pdf = new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.4 test"));
        pdf.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(pdf, "pdf", "page.pdf");

        var sent = await client.PostAsync($"/api/notes/{noteId}/pdf", form);
        Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var pickup = scope.ServiceProvider.GetRequiredService<IOptions<EmailOptions>>().Value.PickupDirectory;
        Assert.True(Directory.Exists(pickup));
        var files = Directory.GetFiles(pickup, "*.eml");
        Assert.Contains(files, path =>
        {
            var text = File.ReadAllText(path);
            return text.Contains("reader@example.com") && text.Contains("application/pdf") && text.Contains("JVBERi0");
        });
    }
}
