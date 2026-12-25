using System.Globalization;
using NoteValut.Application.Validation;

namespace NoteValut.Application.Common;

public sealed class SqlDumpModel
{
    public List<SqlDumpTable> Tables { get; } = [];
    public List<string> Warnings { get; } = [];
}

public sealed class SqlDumpTable
{
    public required string Name { get; init; }
    public List<SqlDumpColumn> Columns { get; } = [];
    public List<SqlDumpForeignKey> ForeignKeys { get; } = [];
    public List<string?[]> Rows { get; } = [];
    public string? PrimaryKey { get; set; }
}

public sealed class SqlDumpColumn
{
    public required string Name { get; init; }
    public required string Kind { get; init; }
    public IReadOnlyList<string> Options { get; init; } = [];
    public bool PrimaryKey { get; set; }
}

public sealed class SqlDumpForeignKey
{
    public required string Column { get; init; }
    public required string TargetTable { get; init; }
    public required string TargetColumn { get; init; }
}

public static class SqlDump
{
    public const int ScriptMax = 1_500_000;

    public static SqlDumpModel Parse(string? script)
    {
        var text = script ?? "";
        if (text.Length > ScriptMax)
        {
            throw new ValidationException("The SQL script is too large.");
        }

        var model = new SqlDumpModel();
        var tables = new Dictionary<string, SqlDumpTable>(StringComparer.OrdinalIgnoreCase);
        foreach (var statement in SplitStatements(text))
        {
            var sql = statement.Trim();
            if (sql.Length == 0)
            {
                continue;
            }

            if (StartsWithWord(sql, "CREATE"))
            {
                ReadCreate(sql, tables, model);
            }
            else if (StartsWithWord(sql, "INSERT") || StartsWithWord(sql, "REPLACE"))
            {
                ReadInsert(sql, tables, model);
            }
            else if (StartsWithWord(sql, "ALTER"))
            {
                ReadAlter(sql, tables, model);
            }
        }

        foreach (var table in tables.Values)
        {
            if (table.PrimaryKey is null)
            {
                table.PrimaryKey = table.Columns.FirstOrDefault(column => column.PrimaryKey)?.Name;
            }

            model.Tables.Add(table);
        }

        return model;
    }

    public static string MapKind(string type, IReadOnlyList<string> enumOptions)
    {
        var value = type.Trim().ToLowerInvariant();
        if (enumOptions.Count > 0 || value is "enum" or "set")
        {
            return "select";
        }

        if (value is "bool" or "boolean" or "bit")
        {
            return "checkbox";
        }

        if (value is "date" or "datetime" or "timestamp" or "timestamptz" or "datetime2" or "smalldatetime")
        {
            return "date";
        }

        if (value.StartsWith("int", StringComparison.Ordinal)
            || value is "integer" or "bigint" or "smallint" or "tinyint" or "mediumint"
            or "decimal" or "numeric" or "real" or "float" or "double" or "money" or "serial"
            or "bigserial" or "smallserial" or "number")
        {
            return "number";
        }

        return "text";
    }

    public static string? NormalizeValue(string kind, string? raw)
    {
        if (raw is null)
        {
            return null;
        }

        var value = raw.Trim();
        if (value.Length == 0)
        {
            return null;
        }

        if (value.Length > PlannerRules.DatabaseValueMax)
        {
            value = value[..PlannerRules.DatabaseValueMax];
        }

        return kind switch
        {
            "checkbox" => value is "1" or "true" or "t" or "yes" or "on" or "TRUE" or "True" ? "true" : "false",
            "date" => NormalizeDate(value),
            "number" => decimal.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out var number)
                ? number.ToString(CultureInfo.InvariantCulture)
                : value,
            _ => value
        };
    }

    private static string? NormalizeDate(string value)
    {
        if (DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var stamp))
        {
            return DateOnly.FromDateTime(stamp).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        return null;
    }

    private static void ReadCreate(string sql, Dictionary<string, SqlDumpTable> tables, SqlDumpModel model)
    {
        var i = 0;
        SkipWord(sql, ref i, "CREATE");
        SkipWs(sql, ref i);
        if (MatchWord(sql, ref i, "TEMPORARY") || MatchWord(sql, ref i, "TEMP"))
        {
            SkipWs(sql, ref i);
        }

        if (!MatchWord(sql, ref i, "TABLE"))
        {
            return;
        }

        SkipWs(sql, ref i);
        if (MatchWord(sql, ref i, "IF"))
        {
            SkipWs(sql, ref i);
            MatchWord(sql, ref i, "NOT");
            SkipWs(sql, ref i);
            MatchWord(sql, ref i, "EXISTS");
            SkipWs(sql, ref i);
        }

        var name = ReadQualifiedName(sql, ref i);
        SkipWs(sql, ref i);
        if (name is null || i >= sql.Length || sql[i] != '(')
        {
            model.Warnings.Add("A CREATE statement was skipped.");
            return;
        }

        var body = ReadBalanced(sql, ref i);
        var table = new SqlDumpTable { Name = name };
        foreach (var part in SplitTop(body, ','))
        {
            ReadTablePart(part.Trim(), table, model);
        }

        if (table.Columns.Count == 0)
        {
            model.Warnings.Add("A CREATE statement was skipped.");
            return;
        }

        tables[name] = table;
    }

    private static void ReadTablePart(string part, SqlDumpTable table, SqlDumpModel model)
    {
        if (part.Length == 0)
        {
            return;
        }

        var i = 0;
        if (MatchWord(part, ref i, "CONSTRAINT"))
        {
            SkipWs(part, ref i);
            ReadIdent(part, ref i);
            SkipWs(part, ref i);
        }

        if (MatchWord(part, ref i, "PRIMARY"))
        {
            SkipWs(part, ref i);
            MatchWord(part, ref i, "KEY");
            var columns = ReadNameList(part, ref i);
            if (columns.Count > 0)
            {
                table.PrimaryKey = columns[0];
                var column = table.Columns.FirstOrDefault(item => string.Equals(item.Name, columns[0], StringComparison.OrdinalIgnoreCase));
                if (column is not null)
                {
                    column.PrimaryKey = true;
                }
            }

            return;
        }

        if (MatchWord(part, ref i, "FOREIGN"))
        {
            ReadForeignKey(part, ref i, table, model);
            return;
        }

        i = 0;
        if (MatchWord(part, ref i, "UNIQUE")
            || MatchWord(part, ref i, "CHECK")
            || MatchWord(part, ref i, "KEY")
            || MatchWord(part, ref i, "INDEX")
            || MatchWord(part, ref i, "FULLTEXT")
            || MatchWord(part, ref i, "SPATIAL")
            || MatchWord(part, ref i, "PERIOD"))
        {
            return;
        }

        ReadColumn(part, table);
    }

    private static void ReadColumn(string part, SqlDumpTable table)
    {
        var i = 0;
        var name = ReadIdent(part, ref i);
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        SkipWs(part, ref i);
        var type = ReadType(part, ref i, out var enumOptions);
        SkipWs(part, ref i);
        var rest = i < part.Length ? part[i..] : "";
        var column = new SqlDumpColumn
        {
            Name = ClipName(name, 40),
            Kind = MapKind(type, enumOptions),
            Options = enumOptions,
            PrimaryKey = ContainsWord(rest, "PRIMARY") && ContainsWord(rest, "KEY")
        };
        table.Columns.Add(column);
        if (column.PrimaryKey)
        {
            table.PrimaryKey = column.Name;
        }

        var references = IndexOfWord(rest, "REFERENCES");
        if (references >= 0)
        {
            var cursor = references + "REFERENCES".Length;
            var target = ReadQualifiedName(rest, ref cursor);
            var targetColumns = ReadNameList(rest, ref cursor);
            if (target is not null)
            {
                table.ForeignKeys.Add(new SqlDumpForeignKey
                {
                    Column = column.Name,
                    TargetTable = target,
                    TargetColumn = targetColumns.FirstOrDefault() ?? "id"
                });
            }
        }
    }

    private static void ReadForeignKey(string part, ref int i, SqlDumpTable table, SqlDumpModel model)
    {
        SkipWs(part, ref i);
        MatchWord(part, ref i, "KEY");
        var columns = ReadNameList(part, ref i);
        SkipWs(part, ref i);
        if (!MatchWord(part, ref i, "REFERENCES"))
        {
            return;
        }

        var target = ReadQualifiedName(part, ref i);
        var targetColumns = ReadNameList(part, ref i);
        if (columns.Count == 0 || target is null)
        {
            return;
        }

        if (columns.Count > 1)
        {
            model.Warnings.Add("A composite foreign key stayed as plain values.");
        }

        table.ForeignKeys.Add(new SqlDumpForeignKey
        {
            Column = ClipName(columns[0], 40),
            TargetTable = target,
            TargetColumn = targetColumns.FirstOrDefault() ?? "id"
        });
    }

    private static void ReadInsert(string sql, Dictionary<string, SqlDumpTable> tables, SqlDumpModel model)
    {
        var i = 0;
        if (!MatchWord(sql, ref i, "INSERT"))
        {
            MatchWord(sql, ref i, "REPLACE");
        }

        SkipWs(sql, ref i);
        MatchWord(sql, ref i, "OR");
        SkipWs(sql, ref i);
        MatchWord(sql, ref i, "REPLACE");
        SkipWs(sql, ref i);
        MatchWord(sql, ref i, "IGNORE");
        SkipWs(sql, ref i);
        if (!MatchWord(sql, ref i, "INTO"))
        {
            return;
        }

        var name = ReadQualifiedName(sql, ref i);
        if (name is null || !tables.TryGetValue(name, out var table))
        {
            return;
        }

        SkipWs(sql, ref i);
        List<string>? columns = null;
        if (i < sql.Length && sql[i] == '(')
        {
            columns = ReadNameList(sql, ref i).Select(column => ClipName(column, 40)).ToList();
        }

        SkipWs(sql, ref i);
        if (!MatchWord(sql, ref i, "VALUES") && !MatchWord(sql, ref i, "VALUE"))
        {
            model.Warnings.Add("An INSERT without VALUES was skipped.");
            return;
        }

        var map = columns ?? table.Columns.Select(column => column.Name).ToList();
        while (i < sql.Length)
        {
            SkipWs(sql, ref i);
            if (i >= sql.Length || sql[i] != '(')
            {
                break;
            }

            var body = ReadBalanced(sql, ref i);
            var values = SplitTop(body, ',').Select(ReadLiteral).ToList();
            var row = new string?[table.Columns.Count];
            for (var index = 0; index < map.Count && index < values.Count; index++)
            {
                var columnIndex = table.Columns.FindIndex(column => string.Equals(column.Name, map[index], StringComparison.OrdinalIgnoreCase));
                if (columnIndex >= 0)
                {
                    row[columnIndex] = values[index];
                }
            }

            table.Rows.Add(row);
            SkipWs(sql, ref i);
            if (i < sql.Length && sql[i] == ',')
            {
                i++;
            }
        }
    }

    private static void ReadAlter(string sql, Dictionary<string, SqlDumpTable> tables, SqlDumpModel model)
    {
        var i = 0;
        SkipWord(sql, ref i, "ALTER");
        SkipWs(sql, ref i);
        if (!MatchWord(sql, ref i, "TABLE"))
        {
            return;
        }

        SkipWs(sql, ref i);
        MatchWord(sql, ref i, "ONLY");
        var name = ReadQualifiedName(sql, ref i);
        if (name is null || !tables.TryGetValue(name, out var table))
        {
            return;
        }

        SkipWs(sql, ref i);
        if (!MatchWord(sql, ref i, "ADD"))
        {
            return;
        }

        SkipWs(sql, ref i);
        if (MatchWord(sql, ref i, "CONSTRAINT"))
        {
            SkipWs(sql, ref i);
            ReadIdent(sql, ref i);
            SkipWs(sql, ref i);
        }

        if (MatchWord(sql, ref i, "FOREIGN"))
        {
            ReadForeignKey(sql, ref i, table, model);
            return;
        }

        if (MatchWord(sql, ref i, "COLUMN"))
        {
            SkipWs(sql, ref i);
        }

        var rest = i < sql.Length ? sql[i..].Trim() : "";
        if (rest.Length > 0 && !StartsWithWord(rest, "PRIMARY") && !StartsWithWord(rest, "UNIQUE") && !StartsWithWord(rest, "CHECK"))
        {
            ReadColumn(rest, table);
        }
    }

    private static IEnumerable<string> SplitStatements(string sql)
    {
        var start = 0;
        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];
            if (c is '\'' or '"' or '`')
            {
                i = SkipQuoted(sql, i, c);
                continue;
            }

            if (c == '[')
            {
                i = SkipUntil(sql, i + 1, ']');
                continue;
            }

            if (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-')
            {
                i = SkipLine(sql, i);
                continue;
            }

            if (c == '#')
            {
                i = SkipLine(sql, i);
                continue;
            }

            if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                i = SkipBlock(sql, i);
                continue;
            }

            if (c == ';')
            {
                yield return sql[start..i];
                start = i + 1;
            }

            i++;
        }

        if (start < sql.Length)
        {
            yield return sql[start..];
        }
    }

    private static List<string> SplitTop(string text, char separator)
    {
        var parts = new List<string>();
        var start = 0;
        var depth = 0;
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c is '\'' or '"' or '`')
            {
                i = SkipQuoted(text, i, c);
                continue;
            }

            if (c == '[')
            {
                i = SkipUntil(text, i + 1, ']');
                continue;
            }

            if (c == '(')
            {
                depth++;
            }
            else if (c == ')')
            {
                depth = Math.Max(0, depth - 1);
            }
            else if (c == separator && depth == 0)
            {
                parts.Add(text[start..i]);
                start = i + 1;
            }

            i++;
        }

        parts.Add(text[start..]);
        return parts;
    }

    private static string ReadBalanced(string sql, ref int i)
    {
        if (i >= sql.Length || sql[i] != '(')
        {
            return "";
        }

        var start = i + 1;
        var depth = 1;
        i++;
        while (i < sql.Length && depth > 0)
        {
            var c = sql[i];
            if (c is '\'' or '"' or '`')
            {
                i = SkipQuoted(sql, i, c);
                continue;
            }

            if (c == '(')
            {
                depth++;
            }
            else if (c == ')')
            {
                depth--;
                if (depth == 0)
                {
                    var body = sql[start..i];
                    i++;
                    return body;
                }
            }

            i++;
        }

        return sql[start..];
    }

    private static string? ReadLiteral(string raw)
    {
        var value = raw.Trim();
        if (value.Length == 0 || value.Equals("NULL", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (value.Equals("TRUE", StringComparison.OrdinalIgnoreCase) || value.Equals("FALSE", StringComparison.OrdinalIgnoreCase))
        {
            return value.ToLowerInvariant();
        }

        if (value[0] is '\'' or '"')
        {
            var quote = value[0];
            var inner = value.Length >= 2 && value[^1] == quote ? value[1..^1] : value[1..];
            return inner.Replace(quote == '\'' ? "''" : "\"\"", quote.ToString(), StringComparison.Ordinal)
                .Replace("\\'", "'", StringComparison.Ordinal)
                .Replace("\\\"", "\"", StringComparison.Ordinal);
        }

        if (value.StartsWith("N'", StringComparison.OrdinalIgnoreCase) && value.Length >= 3)
        {
            return ReadLiteral(value[1..]);
        }

        return value;
    }

    private static string ReadType(string text, ref int i, out IReadOnlyList<string> enumOptions)
    {
        enumOptions = [];
        SkipWs(text, ref i);
        var start = i;
        while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] is '_' or ' '))
        {
            if (text[i] == ' ')
            {
                var next = i + 1;
                SkipWs(text, ref next);
                if (next < text.Length && (MatchAhead(text, next, "PRECISION") || MatchAhead(text, next, "VARYING")))
                {
                    i = next;
                    continue;
                }

                break;
            }

            i++;
        }

        var type = text[start..i].Trim();
        SkipWs(text, ref i);
        if (i < text.Length && text[i] == '(')
        {
            var body = ReadBalanced(text, ref i);
            if (type.Equals("enum", StringComparison.OrdinalIgnoreCase) || type.Equals("set", StringComparison.OrdinalIgnoreCase))
            {
                enumOptions = SplitTop(body, ',')
                    .Select(ReadLiteral)
                    .Where(option => !string.IsNullOrWhiteSpace(option))
                    .Select(option => option!)
                    .Take(12)
                    .ToList();
            }
        }

        return type.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "text";
    }

    private static List<string> ReadNameList(string text, ref int i)
    {
        SkipWs(text, ref i);
        if (i >= text.Length || text[i] != '(')
        {
            return [];
        }

        var body = ReadBalanced(text, ref i);
        return SplitTop(body, ',')
            .Select(part =>
            {
                var cursor = 0;
                return ReadIdent(part, ref cursor);
            })
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!)
            .ToList();
    }

    private static string? ReadQualifiedName(string text, ref int i)
    {
        SkipWs(text, ref i);
        var first = ReadIdent(text, ref i);
        if (first is null)
        {
            return null;
        }

        SkipWs(text, ref i);
        if (i < text.Length && text[i] == '.')
        {
            i++;
            var second = ReadIdent(text, ref i);
            return second ?? first;
        }

        return first;
    }

    private static string? ReadIdent(string text, ref int i)
    {
        SkipWs(text, ref i);
        if (i >= text.Length)
        {
            return null;
        }

        var c = text[i];
        if (c is '"' or '`' or '\'')
        {
            var start = i;
            i = SkipQuoted(text, i, c);
            var raw = text[start..Math.Min(i, text.Length)];
            return raw.Length >= 2 ? raw[1..^1] : raw.Trim(c);
        }

        if (c == '[')
        {
            var end = SkipUntil(text, i + 1, ']');
            var name = text[(i + 1)..Math.Max(i + 1, end - 1)];
            i = end;
            return name;
        }

        var begin = i;
        while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] is '_' or '$'))
        {
            i++;
        }

        return i == begin ? null : text[begin..i];
    }

    private static int SkipQuoted(string text, int i, char quote)
    {
        i++;
        while (i < text.Length)
        {
            if (text[i] == '\\' && i + 1 < text.Length)
            {
                i += 2;
                continue;
            }

            if (text[i] == quote)
            {
                if (i + 1 < text.Length && text[i + 1] == quote)
                {
                    i += 2;
                    continue;
                }

                return i + 1;
            }

            i++;
        }

        return text.Length;
    }

    private static int SkipUntil(string text, int i, char end)
    {
        while (i < text.Length && text[i] != end)
        {
            i++;
        }

        return i < text.Length ? i + 1 : text.Length;
    }

    private static int SkipLine(string text, int i)
    {
        while (i < text.Length && text[i] != '\n')
        {
            i++;
        }

        return i;
    }

    private static int SkipBlock(string text, int i)
    {
        i += 2;
        while (i + 1 < text.Length && !(text[i] == '*' && text[i + 1] == '/'))
        {
            i++;
        }

        return Math.Min(text.Length, i + 2);
    }

    private static void SkipWs(string text, ref int i)
    {
        while (i < text.Length)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                i++;
                continue;
            }

            if (text[i] == '-' && i + 1 < text.Length && text[i + 1] == '-')
            {
                i = SkipLine(text, i);
                continue;
            }

            if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                i = SkipBlock(text, i);
                continue;
            }

            break;
        }
    }

    private static bool MatchWord(string text, ref int i, string word)
    {
        SkipWs(text, ref i);
        if (!MatchAhead(text, i, word))
        {
            return false;
        }

        i += word.Length;
        return true;
    }

    private static void SkipWord(string text, ref int i, string word) => MatchWord(text, ref i, word);

    private static bool MatchAhead(string text, int i, string word)
    {
        if (i + word.Length > text.Length)
        {
            return false;
        }

        if (!text.AsSpan(i, word.Length).Equals(word, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var after = i + word.Length;
        return after >= text.Length || !(char.IsLetterOrDigit(text[after]) || text[after] is '_' or '$');
    }

    private static bool StartsWithWord(string text, string word)
    {
        var i = 0;
        return MatchWord(text, ref i, word);
    }

    private static bool ContainsWord(string text, string word) => IndexOfWord(text, word) >= 0;

    private static int IndexOfWord(string text, string word)
    {
        var i = 0;
        while (i < text.Length)
        {
            if (text[i] is '\'' or '"' or '`')
            {
                i = SkipQuoted(text, i, text[i]);
                continue;
            }

            if (MatchAhead(text, i, word) && (i == 0 || !(char.IsLetterOrDigit(text[i - 1]) || text[i - 1] is '_' or '$')))
            {
                return i;
            }

            i++;
        }

        return -1;
    }

    private static string ClipName(string name, int max)
    {
        var value = name.Trim();
        return value.Length <= max ? value : value[..max];
    }
}
