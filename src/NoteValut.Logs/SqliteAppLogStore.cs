using Microsoft.Data.Sqlite;

namespace NoteValut.Logs;

public sealed class SqliteAppLogStore : IAppLogStore
{
    private const int Keep = 2000;
    private readonly string connectionString;
    private readonly object gate = new();

    public SqliteAppLogStore(string connectionString)
    {
        this.connectionString = connectionString;
        Ensure();
    }

    public void Write(AppLogEntry entry)
    {
        lock (gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText =
                """
                INSERT INTO Logs (At, Level, Category, Message, Exception, UserId, Path, Status, DurationMs)
                VALUES ($at, $level, $category, $message, $exception, $userId, $path, $status, $duration);
                """;
            command.Parameters.AddWithValue("$at", entry.At.ToUniversalTime().ToString("O"));
            command.Parameters.AddWithValue("$level", Trim(entry.Level, 20));
            command.Parameters.AddWithValue("$category", Trim(entry.Category, 180));
            command.Parameters.AddWithValue("$message", Trim(entry.Message, 2000));
            command.Parameters.AddWithValue("$exception", (object?)Trim(entry.Exception, 4000) ?? DBNull.Value);
            command.Parameters.AddWithValue("$userId", (object?)entry.UserId ?? DBNull.Value);
            command.Parameters.AddWithValue("$path", (object?)Trim(entry.Path, 300) ?? DBNull.Value);
            command.Parameters.AddWithValue("$status", (object?)entry.Status ?? DBNull.Value);
            command.Parameters.AddWithValue("$duration", (object?)entry.DurationMs ?? DBNull.Value);
            command.ExecuteNonQuery();

            using var trim = connection.CreateCommand();
            trim.CommandText =
                """
                DELETE FROM Logs
                WHERE Id NOT IN (SELECT Id FROM Logs ORDER BY Id DESC LIMIT $keep);
                """;
            trim.Parameters.AddWithValue("$keep", Keep);
            trim.ExecuteNonQuery();
        }
    }

    public IReadOnlyList<AppLogEntry> Query(AppLogQuery query)
    {
        lock (gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText =
                """
                SELECT Id, At, Level, Category, Message, Exception, UserId, Path, Status, DurationMs
                FROM Logs
                WHERE (UserId IS NULL OR UserId = $userId)
                  AND ($level = '' OR Level = $level)
                  AND ($search = '' OR Message LIKE $like OR Category LIKE $like OR IFNULL(Path, '') LIKE $like)
                ORDER BY Id DESC
                LIMIT $limit;
                """;
            command.Parameters.AddWithValue("$userId", (object?)query.UserId ?? DBNull.Value);
            command.Parameters.AddWithValue("$level", query.Level ?? "");
            var search = query.Search?.Trim() ?? "";
            command.Parameters.AddWithValue("$search", search);
            command.Parameters.AddWithValue("$like", $"%{search}%");
            command.Parameters.AddWithValue("$limit", Math.Clamp(query.Limit, 1, 500));

            var rows = new List<AppLogEntry>();
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                rows.Add(new AppLogEntry(
                    reader.GetInt64(0),
                    DateTimeOffset.Parse(reader.GetString(1)),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.IsDBNull(5) ? null : reader.GetString(5),
                    reader.IsDBNull(6) ? null : reader.GetString(6),
                    reader.IsDBNull(7) ? null : reader.GetString(7),
                    reader.IsDBNull(8) ? null : reader.GetInt32(8),
                    reader.IsDBNull(9) ? null : reader.GetInt32(9)));
            }

            return rows;
        }
    }

    public int Clear(string? userId)
    {
        lock (gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM Logs WHERE UserId = $userId;";
            command.Parameters.AddWithValue("$userId", (object?)userId ?? DBNull.Value);
            return command.ExecuteNonQuery();
        }
    }

    private void Ensure()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            CREATE TABLE IF NOT EXISTS Logs (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                At TEXT NOT NULL,
                Level TEXT NOT NULL,
                Category TEXT NOT NULL,
                Message TEXT NOT NULL,
                Exception TEXT,
                UserId TEXT,
                Path TEXT,
                Status INTEGER,
                DurationMs INTEGER
            );
            CREATE INDEX IF NOT EXISTS IX_Logs_UserId ON Logs (UserId, Id);
            """;
        command.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }

    private static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var text = value.Trim();
        return text.Length <= max ? text : text[..max];
    }
}
