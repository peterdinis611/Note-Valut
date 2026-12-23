using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;

namespace NoteValut.Infrastructure.Tests;

public class DatabaseServiceTests : IAsyncLifetime
{
    private readonly InfraHost _host = new();

    public Task InitializeAsync() => _host.InitializeAsync();

    public Task DisposeAsync() => _host.DisposeAsync().AsTask();

    [Fact]
    public async Task Database_keeps_rows_across_views_and_trash()
    {
        using var scope = _host.Services.CreateScope();
        var databases = scope.ServiceProvider.GetRequiredService<IDatabaseService>();
        var trash = scope.ServiceProvider.GetRequiredService<ITrashService>();
        var search = scope.ServiceProvider.GetRequiredService<ISearchService>();

        var created = await databases.CreateAsync("user-db", new CreateDatabaseRequest("Launch"));
        Assert.Equal("table", created.View);
        Assert.Equal(2, created.Properties.Count);

        var withRow = await databases.AddRowAsync("user-db", created.Id, new SaveDatabaseRowRequest(
            "Write brief",
            new Dictionary<string, string> { ["Status"] = "Doing", ["Date"] = "2026-12-24" }));
        Assert.NotNull(withRow);
        Assert.Single(withRow.Rows);

        var board = await databases.SaveAsync("user-db", created.Id, new SaveDatabaseRequest("Launch", "board"));
        Assert.Equal("board", board?.View);

        var hits = await search.SearchAsync("user-db", new SearchQuery { Term = "Launch" });
        Assert.Contains(hits, hit => hit.Kind == "database" && hit.Id == created.Id);

        Assert.True(await databases.DeleteAsync("user-db", created.Id));
        Assert.Null(await databases.GetAsync("user-db", created.Id));
        var trashed = await trash.ListAsync("user-db");
        Assert.Contains(trashed, item => item.Kind == "database" && item.Id == created.Id);

        Assert.True(await trash.RestoreAsync("user-db", "database", created.Id));
        var restored = await databases.GetAsync("user-db", created.Id);
        Assert.NotNull(restored);
        Assert.Single(restored.Rows);

        Assert.True(await databases.DeleteAsync("user-db", created.Id));
        Assert.True(await trash.PurgeAsync("user-db", "database", created.Id));
        Assert.DoesNotContain(await trash.ListAsync("user-db"), item => item.Id == created.Id);
    }
}
