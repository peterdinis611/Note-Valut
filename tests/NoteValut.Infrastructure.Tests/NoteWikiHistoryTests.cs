using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Dtos;

namespace NoteValut.Infrastructure.Tests;

public class NoteWikiHistoryTests : IAsyncLifetime
{
    private readonly InfraHost _host = new();

    public Task InitializeAsync() => _host.InitializeAsync();

    public Task DisposeAsync() => _host.DisposeAsync().AsTask();

    [Fact]
    public async Task Wiki_links_create_backlinks_and_history_can_restore()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();

        var target = await notes.CreateAsync("user-wiki", new CreateNoteRequest("Lisabon", null, null));
        var source = await notes.CreateAsync("user-wiki", new CreateNoteRequest("Plan", null, null));

        var saved = await notes.SaveAsync("user-wiki", source.Id, new SaveNoteRequest(
            "Plan",
            null,
            [],
            "<p>Meet in [[Lisabon]]</p>"));
        Assert.NotNull(saved);
        Assert.Contains($"/notes/{target.Id}", saved.Content);
        Assert.Contains("data-type=\"wiki\"", saved.Content);

        var backlinks = await notes.BacklinksAsync("user-wiki", target.Id);
        Assert.Single(backlinks);
        Assert.Equal(source.Id, backlinks[0].Id);

        var changed = await notes.SaveAsync("user-wiki", source.Id, new SaveNoteRequest(
            "Plan",
            null,
            [],
            "<p>Changed later</p>"));
        Assert.NotNull(changed);

        var revisions = await notes.ListRevisionsAsync("user-wiki", source.Id);
        Assert.NotEmpty(revisions);

        var restored = await notes.RestoreRevisionAsync("user-wiki", source.Id, revisions[0].Id);
        Assert.NotNull(restored);
        Assert.Contains("Lisabon", restored.Content);

        var look = await notes.SetAppearanceAsync("user-wiki", target.Id, new SaveNoteAppearanceRequest("🗺️", "moss"));
        Assert.Equal("🗺️", look?.Icon);
        Assert.Equal("moss", look?.Cover);
    }

    [Fact]
    public async Task Linked_pages_with_history_can_be_purged_from_trash()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
        var trash = scope.ServiceProvider.GetRequiredService<ITrashService>();

        var target = await notes.CreateAsync("user-wiki-purge", new CreateNoteRequest("Cieľ", null, null));
        var source = await notes.CreateAsync("user-wiki-purge", new CreateNoteRequest("Zdroj", null, null));
        await notes.SaveAsync("user-wiki-purge", source.Id, new SaveNoteRequest(
            "Zdroj",
            null,
            [],
            "<p>Pozri [[Cieľ]]</p>"));
        await notes.SaveAsync("user-wiki-purge", source.Id, new SaveNoteRequest(
            "Zdroj",
            null,
            [],
            "<p>Neskôr</p>"));

        Assert.True(await notes.DeleteAsync("user-wiki-purge", target.Id));
        Assert.True(await notes.DeleteAsync("user-wiki-purge", source.Id));
        Assert.True(await trash.PurgeAsync("user-wiki-purge", "note", target.Id));
        Assert.True(await trash.PurgeAsync("user-wiki-purge", "note", source.Id));
        Assert.Empty(await trash.ListAsync("user-wiki-purge"));
    }

    [Fact]
    public async Task Page_can_keep_a_lucide_icon_and_an_uploaded_cover()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
        var files = scope.ServiceProvider.GetRequiredService<INoteFileService>();

        var page = await notes.CreateAsync("user-look", new CreateNoteRequest("Obal", null, null));
        var other = await notes.CreateAsync("user-look", new CreateNoteRequest("Ina", null, null));
        var icon = await notes.SetAppearanceAsync("user-look", page.Id, new SaveNoteAppearanceRequest("icon:compass", "moss"));
        Assert.Equal("icon:compass", icon?.Icon);
        var catalog = await notes.SetAppearanceAsync("user-look", page.Id, new SaveNoteAppearanceRequest("icon:accessibility", "moss"));
        Assert.Equal("icon:accessibility", catalog?.Icon);
        await Assert.ThrowsAsync<NoteValut.Application.Common.ValidationException>(() =>
            notes.SetAppearanceAsync("user-look", page.Id, new SaveNoteAppearanceRequest("icon:not-a-lucide-mark", "moss")));

        await using var png = new MemoryStream(Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg=="));
        var image = await files.AddAsync("user-look", page.Id, "cover.png", "image/png", png, png.Length);
        var cover = await notes.SetAppearanceAsync("user-look", page.Id, new SaveNoteAppearanceRequest("icon:compass", $"file:{image.Id}"));
        Assert.Equal($"file:{image.Id:D}", cover?.Cover);

        await using var otherPng = new MemoryStream(Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg=="));
        var foreign = await files.AddAsync("user-look", other.Id, "other.png", "image/png", otherPng, otherPng.Length);
        await Assert.ThrowsAsync<NoteValut.Application.Common.ValidationException>(() =>
            notes.SetAppearanceAsync("user-look", page.Id, new SaveNoteAppearanceRequest("icon:compass", $"file:{foreign.Id}")));

        Assert.True(await files.DeleteAsync("user-look", image.Id));
        var cleared = await notes.GetAsync("user-look", page.Id);
        Assert.Null(cleared?.Cover);
    }
}
