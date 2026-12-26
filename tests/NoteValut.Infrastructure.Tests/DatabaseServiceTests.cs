using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Enums;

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

    [Fact]
    public async Task Formula_views_templates_csv_and_buttons_work()
    {
        using var scope = _host.Services.CreateScope();
        var databases = scope.ServiceProvider.GetRequiredService<IDatabaseService>();

        var created = await databases.CreateAsync("user-plus", new CreateDatabaseRequest("Plus"));
        Assert.Equal("status", created.Properties.Single(property => property.Name == "Status").Kind);

        created = (await databases.AddPropertyAsync("user-plus", created.Id, new SaveDatabasePropertyRequest(
            "Label",
            "formula",
            ["concat(title, \" · \", prop(\"Status\"))"])))!;
        created = (await databases.AddPropertyAsync("user-plus", created.Id, new SaveDatabasePropertyRequest("Opened", "created")))!;
        created = (await databases.AddRowAsync("user-plus", created.Id, new SaveDatabaseRowRequest(
            "Write brief",
            new Dictionary<string, string> { ["Status"] = "Doing", ["Date"] = "2026-12-24" })))!;

        Assert.Equal("Write brief · Doing", created.Rows[0].Values["Label"]);
        Assert.False(string.IsNullOrWhiteSpace(created.Rows[0].Values["Opened"]));

        created = (await databases.SaveTemplateAsync("user-plus", created.Id, new SaveDatabaseRowTemplateRequest(
            "Draft",
            "From template",
            new Dictionary<string, string> { ["Status"] = "Todo" })))!;
        var templateId = created.Templates!.Single().Id;
        created = (await databases.AddRowAsync("user-plus", created.Id, new SaveDatabaseRowRequest("", TemplateId: templateId)))!;
        Assert.Contains(created.Rows, row => row.Title == "From template");

        created = (await databases.SaveSavedViewAsync(
            "user-plus",
            created.Id,
            "user-plus",
            new SaveDatabaseSavedViewRequest("Mine", "list", "brief", "title", false)))!;
        Assert.Contains(created.SavedViews!, view => view.Name == "Mine" && view.View == "list");

        var csv = await databases.ExportCsvAsync("user-plus", created.Id);
        Assert.Contains("Write brief", csv);
        var imported = await databases.ImportCsvAsync("user-plus", created.Id, "Title,Status,Date\nImported,Todo,2026-12-26\n");
        Assert.Equal(1, imported.Added);

        created = (await databases.SaveActionAsync("user-plus", created.Id, new SaveDatabaseActionRequest(
            "Done later",
            [new DatabaseActionStepDto("set", "Status", "Done"), new DatabaseActionStepDto("shiftDate", "Date", Days: 7)])))!;
        var rowId = created.Rows.First(row => row.Title == "Write brief").Id;
        created = (await databases.RunActionAsync("user-plus", created.Id, rowId, created.Actions!.Single().Id))!;
        var updated = created.Rows.Single(row => row.Id == rowId);
        Assert.Equal("Done", updated.Values["Status"]);
        Assert.Equal("2026-12-31", updated.Values["Date"]);

        var page = await databases.GetRowPageAsync("user-plus", created.Id, rowId);
        Assert.NotNull(page);
        var comment = await databases.SaveRowCommentAsync(
            "user-plus",
            created.Id,
            rowId,
            "user-plus",
            new SaveDatabaseRowCommentRequest("Looks good"));
        Assert.Equal("Looks good", comment.Body);
    }

    [Fact]
    public async Task Form_chart_and_status_automation_work()
    {
        using var scope = _host.Services.CreateScope();
        var databases = scope.ServiceProvider.GetRequiredService<IDatabaseService>();
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskService>();
        var search = scope.ServiceProvider.GetRequiredService<ISearchService>();

        var created = await databases.CreateAsync("user-form", new CreateDatabaseRequest("Intake"));
        created = (await databases.SaveAsync("user-form", created.Id, new SaveDatabaseRequest("Intake", "form")))!;
        Assert.Equal("form", created.View);

        created = (await databases.SaveFormAsync("user-form", created.Id, new SaveDatabaseFormRequest(true)))!;
        Assert.True(created.FormEnabled);
        Assert.False(string.IsNullOrWhiteSpace(created.FormToken));
        var form = await databases.ReadFormAsync(created.FormToken!);
        Assert.Equal("Intake", form?.Title);

        await databases.SubmitFormAsync(created.FormToken!, new PublicFormSubmitRequest(
            "Public row",
            new Dictionary<string, string> { ["Status"] = "Todo" }));
        created = (await databases.GetAsync("user-form", created.Id))!;
        Assert.Contains(created.Rows, row => row.Title == "Public row");

        created = (await databases.SaveChartAsync("user-form", created.Id, new SaveDatabaseChartRequest("Status")))!;
        Assert.Equal("Status", created.ChartGroup);
        created = (await databases.SaveAsync("user-form", created.Id, new SaveDatabaseRequest("Intake", "chart")))!;
        Assert.Equal("chart", created.View);

        created = (await databases.SaveAutomationAsync("user-form", created.Id, new SaveDatabaseAutomationRequest(
            "Done task",
            "status",
            "Status",
            "Done",
            [new DatabaseActionStepDto("task", "", "Follow up")])))!;
        var row = created.Rows.Single(item => item.Title == "Public row");
        created = (await databases.SaveRowAsync("user-form", created.Id, row.Id, new SaveDatabaseRowRequest(
            row.Title,
            new Dictionary<string, string> { ["Status"] = "Done" })))!;
        var listed = await tasks.ListAsync("user-form", new TaskQuery { Page = 1, PageSize = 20 });
        Assert.Contains(listed.Items, task => task.Title == "Follow up");

        var hits = await search.SearchAsync("user-form", new SearchQuery { Term = "Public", Kind = "row" });
        Assert.Contains(hits, hit => hit.Kind == "row" && hit.Title == "Public row");
    }

    [Fact]
    public async Task Recurring_task_rolls_forward_and_keeps_a_file()
    {
        using var scope = _host.Services.CreateScope();
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskService>();
        var created = await tasks.CreateAsync("user-task", new CreateTaskRequest(
            "Water plants",
            null,
            new DateOnly(2026, 12, 26),
            TaskPriority.Medium,
            null,
            null,
            Recurrence: RecurrenceKind.Daily));
        Assert.Equal(RecurrenceKind.Daily, created.Recurrence);

        await using var body = new MemoryStream("hello task"u8.ToArray());
        var file = await tasks.AddFileAsync("user-task", created.Id, "note.txt", "text/plain", body, body.Length);
        var loaded = await tasks.GetAsync("user-task", created.Id);
        Assert.Contains(loaded!.Files ?? [], item => item.Id == file.Id);

        var done = await tasks.SetStatusAsync("user-task", created.Id, WorkStatus.Done);
        Assert.Equal(WorkStatus.Todo, done?.Status);
        Assert.Equal(new DateOnly(2026, 12, 27), done?.DueDate);
    }
}
