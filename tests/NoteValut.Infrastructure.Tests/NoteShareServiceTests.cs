using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;

namespace NoteValut.Infrastructure.Tests;

public class NoteShareServiceTests : IAsyncLifetime
{
    private readonly InfraHost _host = new();

    public Task InitializeAsync() => _host.InitializeAsync();

    public Task DisposeAsync() => _host.DisposeAsync().AsTask();

    [Fact]
    public async Task Published_link_reads_the_page_and_revoke_closes_it()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
        var shares = scope.ServiceProvider.GetRequiredService<INoteShareService>();

        var note = await notes.CreateAsync("user-share", new CreateNoteRequest("Shared notes", null, Content: "<p>Visible saffron</p>"));
        var published = await shares.PublishAsync("user-share", note.Id);
        Assert.NotNull(published);

        var again = await shares.PublishAsync("user-share", note.Id);
        Assert.Equal(published!.Token, again?.Token);

        var read = await shares.ReadAsync(published.Token);
        Assert.Equal("Shared notes", read?.Title);
        Assert.Contains("Visible saffron", read?.Html);

        var rotated = await shares.PublishAsync("user-share", note.Id, rotate: true);
        Assert.NotEqual(published.Token, rotated?.Token);
        Assert.Null(await shares.ReadAsync(published.Token));
        Assert.NotNull(await shares.ReadAsync(rotated!.Token));

        Assert.True(await shares.RevokeAsync("user-share", note.Id));
        Assert.Null(await shares.ReadAsync(rotated.Token));
        Assert.Null(await shares.GetAsync("user-share", note.Id));
    }

    [Fact]
    public async Task Another_user_cannot_publish_someone_elses_page()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
        var shares = scope.ServiceProvider.GetRequiredService<INoteShareService>();

        var note = await notes.CreateAsync("owner", new CreateNoteRequest("Private", null, Content: "<p>Keep</p>"));
        Assert.Null(await shares.PublishAsync("intruder", note.Id));
        Assert.Null(await shares.GetAsync("owner", note.Id));
    }

    [Fact]
    public async Task Shared_page_rewrites_images_and_locks_tasks()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
        var shares = scope.ServiceProvider.GetRequiredService<INoteShareService>();
        var fileId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

        var note = await notes.CreateAsync("user-share", new CreateNoteRequest(
            "Checklist",
            null,
            Content: $"<p><img src=\"/api/files/{fileId}\" alt=\"scan\"></p><ul data-type=\"taskList\"><li data-checked=\"false\"><label><input type=\"checkbox\"><span></span></label><div><p>Buy milk</p></div></li></ul><p><a href=\"/notes/{Guid.NewGuid()}\">Other</a></p>"));
        var published = await shares.PublishAsync("user-share", note.Id);
        var read = await shares.ReadAsync(published!.Token);

        Assert.Contains($"/read/{published.Token}/files/{fileId}", read?.Html);
        Assert.DoesNotContain("/api/files/", read?.Html);
        Assert.Contains("disabled", read?.Html);
        Assert.Contains("href=\"#\"", read?.Html);
    }

    [Fact]
    public async Task Sending_a_pdf_rejects_a_bad_address_and_a_non_pdf()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
        var shares = scope.ServiceProvider.GetRequiredService<INoteShareService>();
        var note = await notes.CreateAsync("user-share", new CreateNoteRequest("Mail", null));

        var badEmail = await Assert.ThrowsAsync<ValidationException>(() =>
            shares.SendPdfAsync("user-share", note.Id, "not-an-email", "Demo", "en", "%PDF-1.4"u8.ToArray()));
        Assert.Equal("Enter a valid email.", badEmail.Message);

        var badPdf = await Assert.ThrowsAsync<ValidationException>(() =>
            shares.SendPdfAsync("user-share", note.Id, "reader@example.com", "Demo", "en", "hello"u8.ToArray()));
        Assert.Equal("The PDF could not be sent.", badPdf.Message);
    }
}
