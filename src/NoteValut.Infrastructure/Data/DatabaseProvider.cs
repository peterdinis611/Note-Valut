using Microsoft.Extensions.Configuration;

namespace NoteValut.Infrastructure.Data;

public static class DatabaseProvider
{
    public const string Sqlite = "Sqlite";
    public const string Postgres = "Postgres";

    public static bool IsPostgres(string? provider) =>
        string.Equals(provider, Postgres, StringComparison.OrdinalIgnoreCase)
        || string.Equals(provider, "PostgreSQL", StringComparison.OrdinalIgnoreCase);

    public static string Name(IConfiguration config) =>
        IsPostgres(config["Database:Provider"]) ? Postgres : Sqlite;

    public static string VaultConnection(IConfiguration config)
    {
        var postgres = IsPostgres(config["Database:Provider"]);
        var configured = config.GetConnectionString("Default");
        if (postgres)
        {
            if (LooksLikePostgres(configured))
            {
                return configured!;
            }

            var named = config.GetConnectionString("Postgres");
            if (LooksLikePostgres(named))
            {
                return named!;
            }

            throw new InvalidOperationException(
                "PostgreSQL needs ConnectionStrings:Default or ConnectionStrings:Postgres with a Host= connection string.");
        }

        return string.IsNullOrWhiteSpace(configured) ? "Data Source=notevalut.db" : configured;
    }

    public static bool LooksLikePostgres(string? connection) =>
        !string.IsNullOrWhiteSpace(connection)
        && (connection.Contains("Host=", StringComparison.OrdinalIgnoreCase)
            || connection.Contains("Server=", StringComparison.OrdinalIgnoreCase)
            || connection.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
            || connection.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase));
}
