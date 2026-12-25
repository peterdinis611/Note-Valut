using Microsoft.EntityFrameworkCore;

namespace NoteValut.Admin.Auth;

public static class AdminSchema
{
    public static async Task EnsureAsync(AdminDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS Sessions (
                Id TEXT NOT NULL PRIMARY KEY,
                OperatorId TEXT NOT NULL,
                CreatedAtUtc TEXT NOT NULL,
                ExpiresAtUtc TEXT NOT NULL,
                RevokedAtUtc TEXT NULL,
                Ip TEXT NOT NULL DEFAULT ''
            );
            """);
        await TryAddColumn(db, "Operators", "LastLoginUtc", "TEXT NULL");
        await TryAddColumn(db, "Operators", "LastLoginIp", "TEXT NOT NULL DEFAULT ''");
        await TryAddColumn(db, "Operators", "LastFailedUtc", "TEXT NULL");
    }

    private static async Task TryAddColumn(AdminDbContext db, string table, string column, string definition)
    {
        try
        {
#pragma warning disable EF1002
            await db.Database.ExecuteSqlRawAsync($"ALTER TABLE {table} ADD COLUMN {column} {definition};");
#pragma warning restore EF1002
        }
        catch (Exception)
        {
            // The column is already present on databases created by this version.
        }
    }
}
