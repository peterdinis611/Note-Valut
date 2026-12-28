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
                INSERT INTO Logs (At, Level, Category, Message, Exception, UserId, Path, Status, DurationMs, Method, Query, EventId)
                VALUES ($at, $level, $category, $message, $exception, $userId, $path, $status, $duration, $method, $query, $eventId);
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
            command.Parameters.AddWithValue("$method", (object?)Trim(entry.Method, 12) ?? DBNull.Value);
            command.Parameters.AddWithValue("$query", (object?)Trim(entry.Query, 300) ?? DBNull.Value);
            command.Parameters.AddWithValue("$eventId", (object?)entry.EventId ?? DBNull.Value);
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
                SELECT Id, At, Level, Category, Message, Exception, UserId, Path, Status, DurationMs, Method, Query, EventId
                FROM Logs
                WHERE ($userId IS NULL OR UserId IS NULL OR UserId = $userId)
                  AND ($level = '' OR Level = $level OR ($level = 'Error' AND Level = 'Critical'))
                  AND ($source = '' OR ($source = 'request' AND Category = 'NoteValut.Request') OR ($source = 'app' AND Category <> 'NoteValut.Request'))
                  AND ($search = '' OR Message LIKE $like ESCAPE '\' OR Category LIKE $like ESCAPE '\' OR IFNULL(Path, '') LIKE $like ESCAPE '\' OR IFNULL(Method, '') LIKE $like ESCAPE '\' OR IFNULL(Query, '') LIKE $like ESCAPE '\' OR CAST(IFNULL(Status, '') AS TEXT) LIKE $like ESCAPE '\')
                ORDER BY Id DESC
                LIMIT $limit OFFSET $offset;
                """;
            BindFilter(command, query.UserId, query.Level, query.Search, query.Source);
            command.Parameters.AddWithValue("$limit", Math.Clamp(query.Limit, 1, 500));
            command.Parameters.AddWithValue("$offset", Math.Max(0, query.Offset));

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
                    reader.IsDBNull(9) ? null : reader.GetInt32(9),
                    reader.IsDBNull(10) ? null : reader.GetString(10),
                    reader.IsDBNull(11) ? null : reader.GetString(11),
                    reader.IsDBNull(12) ? null : reader.GetInt32(12)));
            }

            return rows;
        }
    }

    public int Count(AppLogQuery query)
    {
        lock (gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText =
                """
                SELECT COUNT(*)
                FROM Logs
                WHERE ($userId IS NULL OR UserId IS NULL OR UserId = $userId)
                  AND ($level = '' OR Level = $level OR ($level = 'Error' AND Level = 'Critical'))
                  AND ($source = '' OR ($source = 'request' AND Category = 'NoteValut.Request') OR ($source = 'app' AND Category <> 'NoteValut.Request'))
                  AND ($search = '' OR Message LIKE $like ESCAPE '\' OR Category LIKE $like ESCAPE '\' OR IFNULL(Path, '') LIKE $like ESCAPE '\' OR IFNULL(Method, '') LIKE $like ESCAPE '\' OR IFNULL(Query, '') LIKE $like ESCAPE '\' OR CAST(IFNULL(Status, '') AS TEXT) LIKE $like ESCAPE '\');
                """;
            BindFilter(command, query.UserId, query.Level, query.Search, query.Source);
            return Convert.ToInt32(command.ExecuteScalar());
        }
    }

    public AppLogSummary Summarize(string? userId, string? search, string? source)
    {
        lock (gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText =
                """
                SELECT
                    COUNT(*),
                    SUM(CASE WHEN Level = 'Information' THEN 1 ELSE 0 END),
                    SUM(CASE WHEN Level = 'Warning' THEN 1 ELSE 0 END),
                    SUM(CASE WHEN Level IN ('Error', 'Critical') THEN 1 ELSE 0 END)
                FROM Logs
                WHERE ($userId IS NULL OR UserId IS NULL OR UserId = $userId)
                  AND ($source = '' OR ($source = 'request' AND Category = 'NoteValut.Request') OR ($source = 'app' AND Category <> 'NoteValut.Request'))
                  AND ($search = '' OR Message LIKE $like ESCAPE '\' OR Category LIKE $like ESCAPE '\' OR IFNULL(Path, '') LIKE $like ESCAPE '\' OR IFNULL(Method, '') LIKE $like ESCAPE '\' OR IFNULL(Query, '') LIKE $like ESCAPE '\' OR CAST(IFNULL(Status, '') AS TEXT) LIKE $like ESCAPE '\');
                """;
            BindFilter(command, userId, null, search, source);
            using var reader = command.ExecuteReader();
            if (!reader.Read())
            {
                return new AppLogSummary(0, 0, 0, 0);
            }

            return new AppLogSummary(
                reader.IsDBNull(0) ? 0 : reader.GetInt32(0),
                reader.IsDBNull(1) ? 0 : Convert.ToInt32(reader.GetValue(1)),
                reader.IsDBNull(2) ? 0 : Convert.ToInt32(reader.GetValue(2)),
                reader.IsDBNull(3) ? 0 : Convert.ToInt32(reader.GetValue(3)));
        }
    }

    public int Clear(string? userId)
    {
        lock (gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            if (string.IsNullOrWhiteSpace(userId))
            {
                command.CommandText = "DELETE FROM Logs;";
            }
            else
            {
                command.CommandText = "DELETE FROM Logs WHERE UserId = $userId;";
                command.Parameters.AddWithValue("$userId", userId);
            }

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
                DurationMs INTEGER,
                Method TEXT,
                Query TEXT,
                EventId INTEGER
            );
            CREATE INDEX IF NOT EXISTS IX_Logs_UserId ON Logs (UserId, Id);
            """;
        command.ExecuteNonQuery();
        AddColumn(connection, "Method", "TEXT");
        AddColumn(connection, "Query", "TEXT");
        AddColumn(connection, "EventId", "INTEGER");
    }

    private static void AddColumn(SqliteConnection connection, string name, string type)
    {
        using var info = connection.CreateCommand();
        info.CommandText = "PRAGMA table_info(Logs);";
        using var reader = info.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), name, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        reader.Close();
        using var alter = connection.CreateCommand();
        if (name is not ("Method" or "Query" or "EventId") || type is not ("TEXT" or "INTEGER"))
        {
            throw new InvalidOperationException("Unexpected log schema change.");
        }

        alter.CommandText = $"ALTER TABLE Logs ADD COLUMN {name} {type};";
        alter.ExecuteNonQuery();
    }

    private static void BindFilter(SqliteCommand command, string? userId, string? level, string? search, string? source)
    {
        command.Parameters.AddWithValue("$userId", (object?)userId ?? DBNull.Value);
        command.Parameters.AddWithValue("$level", level ?? "");
        command.Parameters.AddWithValue("$source", source ?? "");
        var term = (search ?? "").Replace("\0", "", StringComparison.Ordinal).Trim();
        if (term.Length > 120)
        {
            term = term[..120];
        }

        command.Parameters.AddWithValue("$search", term);
        command.Parameters.AddWithValue("$like", $"%{EscapeLike(term)}%");
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);

    private static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var text = value.Trim();
        return text.Length <= max ? text : text[..max];
    }
}
