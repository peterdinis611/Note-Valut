using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.Internal;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using Npgsql.EntityFrameworkCore.PostgreSQL.Migrations;

namespace NoteValut.Infrastructure.Data;

/// <summary>
/// Vault migrations were scaffolded for SQLite, so they carry TEXT and INTEGER store types.
/// PostgreSQL applies the same history after those types are mapped to native columns.
/// </summary>
#pragma warning disable EF1001
public sealed class SqliteToNpgsqlMigrationsSqlGenerator(
    MigrationsSqlGeneratorDependencies dependencies,
    INpgsqlSingletonOptions npgsqlOptions) : NpgsqlMigrationsSqlGenerator(dependencies, npgsqlOptions)
#pragma warning restore EF1001
{
    public override IReadOnlyList<MigrationCommand> Generate(
        IReadOnlyList<MigrationOperation> operations,
        IModel? model = null,
        MigrationsSqlGenerationOptions options = MigrationsSqlGenerationOptions.Default)
    {
        foreach (var operation in operations)
        {
            Rewrite(operation);
        }

        return base.Generate(operations, model, options);
    }

    private static void Rewrite(MigrationOperation operation)
    {
        switch (operation)
        {
            case CreateTableOperation table:
                foreach (var column in table.Columns)
                {
                    Rewrite(column);
                }

                break;
            case AlterColumnOperation alter:
                Rewrite(alter);
                if (alter.OldColumn is not null)
                {
                    Rewrite(alter.OldColumn);
                }

                break;
            case ColumnOperation column:
                Rewrite(column);
                break;
        }
    }

    private static void Rewrite(ColumnOperation column)
    {
        if (IsSqliteStoreType(column.ColumnType))
        {
            column.ColumnType = MapStoreType(column);
        }

        if (column.FindAnnotation("Sqlite:Autoincrement")?.Value is true
            && column.FindAnnotation("Npgsql:ValueGenerationStrategy") is null)
        {
            column.AddAnnotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);
        }
    }

    private static string MapStoreType(ColumnOperation column)
    {
        var clr = Nullable.GetUnderlyingType(column.ClrType) ?? column.ClrType;
        if (clr == typeof(bool)) return "boolean";
        if (clr == typeof(Guid)) return "uuid";
        if (clr == typeof(DateTimeOffset) || clr == typeof(DateTime)) return "timestamp with time zone";
        if (clr == typeof(DateOnly)) return "date";
        if (clr == typeof(TimeOnly)) return "time without time zone";
        if (clr == typeof(long)) return "bigint";
        if (clr == typeof(int) || clr.IsEnum) return "integer";
        if (clr == typeof(short)) return "smallint";
        if (clr == typeof(byte)) return "smallint";
        if (clr == typeof(float) || clr == typeof(double)) return "double precision";
        if (clr == typeof(decimal)) return "numeric";
        if (clr == typeof(byte[])) return "bytea";
        if (clr == typeof(string))
        {
            return column.MaxLength is > 0 ? $"character varying({column.MaxLength})" : "text";
        }

        return column.ColumnType ?? "text";
    }

    private static bool IsSqliteStoreType(string? storeType)
    {
        if (string.IsNullOrWhiteSpace(storeType))
        {
            return false;
        }

        return storeType.Equals("TEXT", StringComparison.OrdinalIgnoreCase)
               || storeType.Equals("INTEGER", StringComparison.OrdinalIgnoreCase)
               || storeType.Equals("REAL", StringComparison.OrdinalIgnoreCase)
               || storeType.Equals("BLOB", StringComparison.OrdinalIgnoreCase)
               || storeType.Equals("NUMERIC", StringComparison.OrdinalIgnoreCase);
    }
}
