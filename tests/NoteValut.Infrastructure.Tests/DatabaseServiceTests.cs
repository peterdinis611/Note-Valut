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

    [Fact]
    public async Task Database_keeps_relation_multi_and_saved_view()
    {
        using var scope = _host.Services.CreateScope();
        var databases = scope.ServiceProvider.GetRequiredService<IDatabaseService>();

        var trips = await databases.CreateAsync("user-rel", new CreateDatabaseRequest("Trips"));
        var costs = await databases.CreateAsync("user-rel", new CreateDatabaseRequest("Costs"));
        trips = (await databases.AddRowAsync("user-rel", trips.Id, new SaveDatabaseRowRequest("Lisbon")))!;
        costs = (await databases.AddPropertyAsync("user-rel", costs.Id, new SaveDatabasePropertyRequest("Trip", "relation", [trips.Id.ToString("D")])))!;
        costs = (await databases.AddPropertyAsync("user-rel", costs.Id, new SaveDatabasePropertyRequest("Tags", "multi", ["Food", "Stay"])))!;
        costs = (await databases.AddRowAsync("user-rel", costs.Id, new SaveDatabaseRowRequest(
            "Hotel",
            new Dictionary<string, string>
            {
                ["Trip"] = trips.Rows[0].Id.ToString("D"),
                ["Tags"] = "Stay"
            })))!;

        Assert.Equal(trips.Rows[0].Id.ToString("D"), costs.Rows[0].Values["Trip"]);
        Assert.Equal("Stay", costs.Rows[0].Values["Tags"]);

        var viewed = await databases.SaveViewAsync("user-rel", costs.Id, new SaveDatabaseViewRequest("Hotel", "title", true));
        Assert.Equal("Hotel", viewed?.Filter);
        Assert.Equal("title", viewed?.SortKey);
        Assert.True(viewed?.SortDesc);
    }

    [Fact]
    public async Task Import_sql_creates_tables_rows_and_relations()
    {
        using var scope = _host.Services.CreateScope();
        var databases = scope.ServiceProvider.GetRequiredService<IDatabaseService>();

        var script = """
            CREATE TABLE customers (
              id INTEGER PRIMARY KEY,
              name TEXT NOT NULL
            );
            CREATE TABLE orders (
              id INTEGER PRIMARY KEY,
              customer_id INTEGER REFERENCES customers(id),
              total REAL
            );
            INSERT INTO customers VALUES (1, 'Ada');
            INSERT INTO orders VALUES (10, 1, 42.5);
            """;
        var imported = await databases.ImportSqlAsync("user-sql", script);

        Assert.Equal(2, imported.TableCount);
        Assert.Equal(2, imported.RowCount);
        Assert.Equal(1, imported.RelationCount);

        var schema = await databases.SchemaAsync("user-sql");
        var orders = schema.Tables.Single(table => table.Title == "orders");
        var customers = schema.Tables.Single(table => table.Title == "customers");
        Assert.Contains(schema.Links, link => link.FromId == orders.Id && link.ToId == customers.Id && link.Property == "customer_id");

        var orderRows = await databases.GetAsync("user-sql", orders.Id);
        Assert.NotNull(orderRows);
        var customerRows = await databases.GetAsync("user-sql", customers.Id);
        Assert.NotNull(customerRows);
        var customerId = customerRows.Rows.Single().Id.ToString("D");
        Assert.Equal(customerId, orderRows.Rows.Single().Values["customer_id"]);
        Assert.Equal("Ada", customerRows.Rows.Single().Title);
    }

    [Fact]
    public async Task Relation_and_rollup_count_linked_rows()
    {
        using var scope = _host.Services.CreateScope();
        var databases = scope.ServiceProvider.GetRequiredService<IDatabaseService>();

        var books = await databases.CreateAsync("user-roll", new CreateDatabaseRequest("Books"));
        books = (await databases.AddRowAsync("user-roll", books.Id, new SaveDatabaseRowRequest("Dune")))!;
        books = (await databases.AddRowAsync("user-roll", books.Id, new SaveDatabaseRowRequest("Solaris")))!;

        var shelves = await databases.CreateAsync("user-roll", new CreateDatabaseRequest("Shelves"));
        shelves = (await databases.AddPropertyAsync("user-roll", shelves.Id, new SaveDatabasePropertyRequest("Books", "relation", [books.Id.ToString("D")])))!;
        shelves = (await databases.AddPropertyAsync("user-roll", shelves.Id, new SaveDatabasePropertyRequest("Count", "rollup", ["Books", "", "count"])))!;
        shelves = (await databases.AddRowAsync("user-roll", shelves.Id, new SaveDatabaseRowRequest(
            "Sci-fi",
            new Dictionary<string, string> { ["Books"] = $"{books.Rows[0].Id:D},{books.Rows[1].Id:D}" })))!;

        Assert.Equal("2", shelves.Rows[0].Values["Count"]);
        Assert.Equal("rollup", shelves.Properties.Single(property => property.Name == "Count").Kind);
    }
}
