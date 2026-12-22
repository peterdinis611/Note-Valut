using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using NoteValut.Application.Dtos;

namespace NoteValut.Web.Tests;

public class FileAndAppsApiTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public FileAndAppsApiTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Text_files_can_be_uploaded_and_downloaded()
    {
        var (client, _, userId) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var noteId = await TestAccounts.FirstNoteIdAsync(_factory, userId);

        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent("hello vault"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        form.Add(file, "file", "notes.txt");

        var uploaded = await client.PostAsync($"/api/notes/{noteId}/files", form);
        Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
        var saved = await uploaded.Content.ReadFromJsonAsync<NoteFileDto>();
        Assert.Equal("notes.txt", saved?.FileName);

        var download = await client.GetAsync($"/api/files/{saved!.Id}/download");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("nosniff", download.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("hello vault", await download.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Executable_uploads_are_rejected()
    {
        var (client, _, userId) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var noteId = await TestAccounts.FirstNoteIdAsync(_factory, userId);

        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent("MZ"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", "payload.exe");

        var uploaded = await client.PostAsync($"/api/notes/{noteId}/files", form);
        Assert.Equal(HttpStatusCode.BadRequest, uploaded.StatusCode);
    }

    [Fact]
    public async Task Another_user_cannot_download_someone_elses_file()
    {
        var (alice, _, aliceId) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var (bob, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var noteId = await TestAccounts.FirstNoteIdAsync(_factory, aliceId);

        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent("secret"u8.ToArray()), "file", "secret.txt");
        var uploaded = await alice.PostAsync($"/api/notes/{noteId}/files", form);
        uploaded.EnsureSuccessStatusCode();
        var saved = await uploaded.Content.ReadFromJsonAsync<NoteFileDto>();

        var stolen = await bob.GetAsync($"/api/files/{saved!.Id}");
        Assert.Equal(HttpStatusCode.NotFound, stolen.StatusCode);
    }

    [Fact]
    public async Task Ai_connection_rejects_metadata_addresses()
    {
        var client = await TestAccounts.DemoAsync(_factory);
        var saved = await client.PutAsJsonAsync("/api/ai", new SaveAiRequest
        {
            BaseUrl = "https://169.254.169.254/latest",
            Model = "gpt-4o-mini",
            ApiKey = "sk-test-key-123"
        });
        Assert.Equal(HttpStatusCode.BadRequest, saved.StatusCode);
    }

    [Fact]
    public async Task Png_upload_with_wrong_contents_is_rejected()
    {
        var (client, _, userId) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var noteId = await TestAccounts.FirstNoteIdAsync(_factory, userId);

        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent("not-a-png"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "file", "shot.png");

        var uploaded = await client.PostAsync($"/api/notes/{noteId}/files", form);
        Assert.Equal(HttpStatusCode.BadRequest, uploaded.StatusCode);
    }

    [Fact]
    public async Task Ai_connection_rejects_private_network_addresses()
    {
        var client = await TestAccounts.DemoAsync(_factory);
        var saved = await client.PutAsJsonAsync("/api/ai", new SaveAiRequest
        {
            BaseUrl = "https://10.1.2.3/v1",
            Model = "gpt-4o-mini",
            ApiKey = "sk-test-key-123"
        });
        Assert.Equal(HttpStatusCode.BadRequest, saved.StatusCode);
    }

    [Fact]
    public async Task Jira_connection_rejects_loopback_https()
    {
        var client = await TestAccounts.DemoAsync(_factory);
        var saved = await client.PutAsJsonAsync("/api/jira", new ConnectJiraRequest
        {
            SiteUrl = "https://127.0.0.1",
            Email = "ada@example.com",
            ApiToken = "jira-token"
        });
        Assert.Equal(HttpStatusCode.BadRequest, saved.StatusCode);
    }
}
