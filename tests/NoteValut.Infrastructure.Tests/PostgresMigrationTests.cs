using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NoteValut.Infrastructure.Data;

namespace NoteValut.Infrastructure.Tests;

public class PostgresMigrationTests
{
    [Fact]
    public void Postgres_provider_uses_the_named_connection_when_default_is_sqlite()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "Postgres",
                ["ConnectionStrings:Default"] = "Data Source=notevalut.db",
                ["ConnectionStrings:Postgres"] = "Host=localhost;Database=notevalut;Username=postgres;Password=postgres"
            })
            .Build();

        Assert.Equal(
            "Host=localhost;Database=notevalut;Username=postgres;Password=postgres",
            DatabaseProvider.VaultConnection(config));
    }

    [Fact]
    public async Task Sqlite_migrations_apply_to_postgres_when_a_server_is_configured()
    {
        var connection = Environment.GetEnvironmentVariable("NOTEVALUT_PG");
        if (string.IsNullOrWhiteSpace(connection))
        {
            return;
        }

        var options = new DbContextOptionsBuilder<NoteValutDbContext>()
            .UseNpgsql(connection)
            .ReplaceService<Microsoft.EntityFrameworkCore.Migrations.IMigrationsSqlGenerator, SqliteToNpgsqlMigrationsSqlGenerator>()
            .ConfigureWarnings(warnings => warnings.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning))
            .Options;

        await using var db = new NoteValutDbContext(options);
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();

        Assert.True(await db.Database.CanConnectAsync());
        Assert.Equal(0, await db.SupportTickets.CountAsync());
        Assert.Contains(
            await db.Database.GetAppliedMigrationsAsync(),
            name => name.Contains("SupportTickets", StringComparison.Ordinal));
        Assert.Equal("boolean", await ColumnTypeAsync(db, "AspNetUsers", "EmailConfirmed"));
        Assert.Equal("timestamp with time zone", await ColumnTypeAsync(db, "AspNetUsers", "LockoutEnd"));
        Assert.Equal("uuid", await ColumnTypeAsync(db, "SupportTickets", "Id"));
        Assert.Equal("date", await ColumnTypeAsync(db, "Tasks", "DueDate"));

        await db.Database.EnsureDeletedAsync();
    }

    private static async Task<string> ColumnTypeAsync(NoteValutDbContext db, string table, string column)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        if (command.Connection!.State != System.Data.ConnectionState.Open)
        {
            await command.Connection.OpenAsync();
        }

        command.CommandText =
            """
            SELECT data_type
            FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name = @table AND column_name = @column
            """;
        var tableParam = command.CreateParameter();
        tableParam.ParameterName = "table";
        tableParam.Value = table;
        command.Parameters.Add(tableParam);
        var columnParam = command.CreateParameter();
        columnParam.ParameterName = "column";
        columnParam.Value = column;
        command.Parameters.Add(columnParam);
        return (string)(await command.ExecuteScalarAsync() ?? "");
    }
}
