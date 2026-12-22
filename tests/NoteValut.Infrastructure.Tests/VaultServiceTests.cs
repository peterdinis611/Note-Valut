using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Enums;

namespace NoteValut.Infrastructure.Tests;

public class VaultServiceTests : IAsyncLifetime
{
    private readonly InfraHost _host = new();

    public Task InitializeAsync() => _host.InitializeAsync();

    public Task DisposeAsync() => _host.DisposeAsync().AsTask();

    [Fact]
    public async Task Notes_are_paged_and_searchable_by_body()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
        var search = scope.ServiceProvider.GetRequiredService<ISearchService>();

        for (var i = 1; i <= 9; i++)
        {
            var created = await notes.CreateAsync("user-a", new CreateNoteRequest($"Page {i}", null, Content: $"<p>Body {i} saffron</p>"));
            await notes.SaveAsync("user-a", created.Id, new SaveNoteRequest($"Page {i}", null, [], $"<p>Body {i} saffron</p>"));
        }

        var first = await notes.ListPagedAsync("user-a", new NoteQuery { Page = 1, PageSize = 4 });
        Assert.Equal(4, first.Items.Count);
        Assert.Equal(9, first.TotalCount);
        Assert.Equal(3, first.TotalPages);

        var found = await notes.ListPagedAsync("user-a", new NoteQuery { Search = "saffron", Page = 1, PageSize = 8 });
        Assert.Equal(9, found.TotalCount);

        var hits = await search.SearchAsync("user-a", new SearchQuery { Term = "saffron", Limit = 12 });
        Assert.Contains(hits, hit => hit.Kind == "note" && hit.Title == "Page 1");
    }

    [Fact]
    public async Task Nested_pages_stay_with_their_parent_in_the_library()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
        var search = scope.ServiceProvider.GetRequiredService<ISearchService>();

        var parent = await notes.CreateAsync("user-nest", new CreateNoteRequest("Meeting notes", null));
        var child = await notes.CreateAsync("user-nest", new CreateNoteRequest("Untitled", null, parent.Id, "<p>Agenda saffron nest</p>"));
        await notes.SaveAsync("user-nest", child.Id, new SaveNoteRequest("Untitled", null, [], "<p>Agenda saffron nest</p>"));

        var library = await notes.ListPagedAsync("user-nest", new NoteQuery
        {
            RootsOnly = true,
            IncludeDescendants = true,
            Page = 1,
            PageSize = 8
        });

        Assert.Equal(1, library.TotalCount);
        Assert.Contains(library.Items, item => item.Id == parent.Id && item.ParentId is null);
        var nested = Assert.Single(library.Items, item => item.Id == child.Id);
        Assert.Equal(parent.Id, nested.ParentId);
        Assert.Equal("Meeting notes", nested.ParentTitle);

        var hits = await search.SearchAsync("user-nest", new SearchQuery { Term = "saffron nest", Limit = 12 });
        var hit = Assert.Single(hits, item => item.Id == child.Id);
        Assert.Equal("Meeting notes", hit.Detail);
    }

    [Fact]
    public async Task Notes_are_isolated_between_users()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();

        var created = await notes.CreateAsync("user-a", new CreateNoteRequest("Alpha", null));
        Assert.Null(await notes.GetAsync("user-b", created.Id));
        Assert.NotNull(await notes.GetAsync("user-a", created.Id));
    }

    [Fact]
    public async Task Saving_a_note_strips_scripts()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
        var created = await notes.CreateAsync("user-a", new CreateNoteRequest("Safe", null));

        var saved = await notes.SaveAsync("user-a", created.Id, new SaveNoteRequest(
            "Safe",
            null,
            [],
            """<p>Keep</p><script>alert(1)</script>"""));

        Assert.NotNull(saved);
        Assert.Contains("Keep", saved.Content);
        Assert.DoesNotContain("script", saved.Content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Tags_can_be_created_and_stay_with_their_owner()
    {
        using var scope = _host.Services.CreateScope();
        var tags = scope.ServiceProvider.GetRequiredService<ITagService>();

        var created = await tags.CreateAsync("user-tag", new CreateTagRequest("#Travel", "#3dba7a"));
        Assert.Equal("Travel", created.Name);
        Assert.Equal("#3dba7a", created.Color);

        var listed = await tags.ListAsync("user-tag");
        Assert.Contains(listed, tag => tag.Id == created.Id && tag.Name == "Travel");
        Assert.DoesNotContain(await tags.ListAsync("user-b"), tag => tag.Id == created.Id);

        var duplicate = await Assert.ThrowsAsync<ValidationException>(() =>
            tags.CreateAsync("user-tag", new CreateTagRequest("travel")));
        Assert.Contains("already exists", duplicate.Message);
    }

    [Fact]
    public async Task Tasks_are_isolated_and_created_as_todo()
    {
        using var scope = _host.Services.CreateScope();
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskService>();

        var created = await tasks.CreateAsync("user-a", new CreateTaskRequest("Write tests", "Cover auth", null, TaskPriority.High, null, ["qa"]));
        Assert.Equal(WorkStatus.Todo, created.Status);
        Assert.Contains("qa", created.Tags);
        Assert.Null(await tasks.GetAsync("user-b", created.Id));

        var moved = await tasks.SetStatusAsync("user-a", created.Id, WorkStatus.Done);
        Assert.Equal(WorkStatus.Done, moved?.Status);
    }

    [Fact]
    public async Task Blank_task_title_is_rejected()
    {
        using var scope = _host.Services.CreateScope();
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskService>();
        var error = await Assert.ThrowsAsync<ValidationException>(() =>
            tasks.CreateAsync("user-a", new CreateTaskRequest(" ", null, null, TaskPriority.Medium, null, null)));
        Assert.Contains("Title is required.", error.Errors);
    }

    [Fact]
    public async Task Files_reject_dangerous_types_and_stay_on_the_owner_note()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
        var files = scope.ServiceProvider.GetRequiredService<INoteFileService>();
        var note = await notes.CreateAsync("user-a", new CreateNoteRequest("Files", null));

        await using var exe = new MemoryStream("MZ"u8.ToArray());
        var blocked = await Assert.ThrowsAsync<ValidationException>(() =>
            files.AddAsync("user-a", note.Id, "payload.exe", "application/octet-stream", exe, exe.Length));
        Assert.Contains("cannot be attached", blocked.Message);

        await using var html = new MemoryStream("<script>alert(1)</script>"u8.ToArray());
        await Assert.ThrowsAsync<ValidationException>(() =>
            files.AddAsync("user-a", note.Id, "page.html", "text/html", html, html.Length));

        await using var fakePng = new MemoryStream("not-a-png"u8.ToArray());
        await Assert.ThrowsAsync<ValidationException>(() =>
            files.AddAsync("user-a", note.Id, "shot.png", "image/png", fakePng, fakePng.Length));

        await using var text = new MemoryStream("hello vault"u8.ToArray());
        var saved = await files.AddAsync("user-a", note.Id, "notes.txt", "text/plain", text, text.Length);
        Assert.Equal("text", saved.Kind);
        Assert.Equal("text/plain", saved.ContentType);

        await Assert.ThrowsAsync<ValidationException>(() => files.ListAsync("user-b", note.Id));

        var listed = await files.ListAsync("user-a", note.Id);
        Assert.Single(listed);
        Assert.Null(await files.OpenAsync("user-b", saved.Id));
        Assert.NotNull(await files.OpenAsync("user-a", saved.Id));
        Assert.False(await files.DeleteAsync("user-b", saved.Id));
        Assert.True(await files.DeleteAsync("user-a", saved.Id));
    }

    [Fact]
    public async Task Oversized_files_are_rejected()
    {
        using var scope = _host.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
        var files = scope.ServiceProvider.GetRequiredService<INoteFileService>();
        var note = await notes.CreateAsync("user-a", new CreateNoteRequest("Big", null));
        await using var stream = new MemoryStream("tiny"u8.ToArray());

        var error = await Assert.ThrowsAsync<ValidationException>(() =>
            files.AddAsync("user-a", note.Id, "big.txt", "text/plain", stream, NoteValut.Infrastructure.Services.NoteFileService.MaxBytes + 1));
        Assert.Contains("12 MB", error.Message);
    }
}
