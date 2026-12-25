using System.Globalization;
using System.Text;

namespace NoteValut.Infrastructure.Services;

internal static class DatabaseFormula
{
    public static string Evaluate(string? expression, IReadOnlyDictionary<string, string> values, string title)
    {
        var source = (expression ?? "").Trim();
        if (source.Length == 0)
        {
            return "";
        }

        try
        {
            var parser = new Parser(source, values, title);
            return parser.Parse();
        }
        catch (FormulaException)
        {
            return "";
        }
    }

    public static void Require(string? expression)
    {
        var source = (expression ?? "").Trim();
        if (source.Length == 0)
        {
            throw new NoteValut.Application.Common.ValidationException("Write a formula.");
        }

        if (source.Length > 400)
        {
            throw new NoteValut.Application.Common.ValidationException("A formula can be at most 400 characters.");
        }

        try
        {
            _ = new Parser(source, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), "").Parse();
        }
        catch (FormulaException ex)
        {
            throw new NoteValut.Application.Common.ValidationException(ex.Message);
        }
    }

    private sealed class FormulaException(string message) : Exception(message);

    private sealed class Parser(string source, IReadOnlyDictionary<string, string> values, string title)
    {
        private int index;

        public string Parse()
        {
            var value = ReadOr();
            Skip();
            if (index < source.Length)
            {
                throw new FormulaException("That formula has extra characters.");
            }

            return Format(value);
        }

        private object ReadOr()
        {
            var left = ReadAnd();
            while (MatchWord("or"))
            {
                left = Truthy(left) || Truthy(ReadAnd());
            }

            return left;
        }

        private object ReadAnd()
        {
            var left = ReadCompare();
            while (MatchWord("and"))
            {
                left = Truthy(left) && Truthy(ReadCompare());
            }

            return left;
        }

        private object ReadCompare()
        {
            var left = ReadAdd();
            Skip();
            if (Match("==") || Match("="))
            {
                return Same(left, ReadAdd());
            }

            if (Match("!=") || Match("<>"))
            {
                return !Same(left, ReadAdd());
            }

            if (Match(">="))
            {
                return Number(left) >= Number(ReadAdd());
            }

            if (Match("<="))
            {
                return Number(left) <= Number(ReadAdd());
            }

            if (Match(">"))
            {
                return Number(left) > Number(ReadAdd());
            }

            if (Match("<"))
            {
                return Number(left) < Number(ReadAdd());
            }

            return left;
        }

        private object ReadAdd()
        {
            var left = ReadMul();
            while (true)
            {
                Skip();
                if (Match("+"))
                {
                    var right = ReadMul();
                    left = left is string || right is string
                        ? Format(left) + Format(right)
                        : Number(left) + Number(right);
                    continue;
                }

                if (Match("-"))
                {
                    left = Number(left) - Number(ReadMul());
                    continue;
                }

                return left;
            }
        }

        private object ReadMul()
        {
            var left = ReadUnary();
            while (true)
            {
                Skip();
                if (Match("*"))
                {
                    left = Number(left) * Number(ReadUnary());
                    continue;
                }

                if (Match("/"))
                {
                    var right = Number(ReadUnary());
                    left = right == 0 ? 0 : Number(left) / right;
                    continue;
                }

                return left;
            }
        }

        private object ReadUnary()
        {
            Skip();
            if (Match("-"))
            {
                return -Number(ReadUnary());
            }

            if (MatchWord("not"))
            {
                return !Truthy(ReadUnary());
            }

            return ReadPrimary();
        }

        private object ReadPrimary()
        {
            Skip();
            if (index >= source.Length)
            {
                throw new FormulaException("That formula is incomplete.");
            }

            if (source[index] is '"' or '\'')
            {
                return ReadString();
            }

            if (char.IsDigit(source[index]) || source[index] == '.')
            {
                return ReadNumber();
            }

            if (source[index] == '{')
            {
                index++;
                var name = ReadUntil('}');
                return Lookup(name);
            }

            if (source[index] == '(')
            {
                index++;
                var inner = ReadOr();
                Expect(')');
                return inner;
            }

            var word = ReadWord();
            Skip();
            if (index < source.Length && source[index] == '(')
            {
                index++;
                var args = new List<object>();
                Skip();
                if (index < source.Length && source[index] != ')')
                {
                    args.Add(ReadOr());
                    Skip();
                    while (Match(","))
                    {
                        args.Add(ReadOr());
                        Skip();
                    }
                }

                Expect(')');
                return Call(word, args);
            }

            if (word.Equals("title", StringComparison.OrdinalIgnoreCase))
            {
                return title;
            }

            if (word.Equals("true", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (word.Equals("false", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return Lookup(word);
        }

        private object Call(string name, IReadOnlyList<object> args)
        {
            var key = name.ToLowerInvariant();
            return key switch
            {
                "prop" => Lookup(Format(Arg(args, 0))),
                "concat" => string.Concat(args.Select(Format)),
                "if" => Truthy(Arg(args, 0)) ? Arg(args, 1) : args.Count > 2 ? args[2] : "",
                "and" => args.All(Truthy),
                "or" => args.Any(Truthy),
                "not" => !Truthy(Arg(args, 0)),
                "length" => (decimal)Format(Arg(args, 0)).Length,
                "contains" => Format(Arg(args, 0)).Contains(Format(Arg(args, 1)), StringComparison.OrdinalIgnoreCase),
                "empty" => string.IsNullOrWhiteSpace(Format(Arg(args, 0))),
                "today" => DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                "dateadd" => ShiftDate(Format(Arg(args, 0)), (int)Number(args.Count > 1 ? args[1] : 0)),
                "datediff" => DiffDays(Format(Arg(args, 0)), Format(args.Count > 1 ? args[1] : "")),
                "round" => Math.Round(Number(Arg(args, 0)), args.Count > 1 ? (int)Number(args[1]) : 0),
                "abs" => Math.Abs(Number(Arg(args, 0))),
                "min" => args.Count == 0 ? 0 : args.Min(Number),
                "max" => args.Count == 0 ? 0 : args.Max(Number),
                _ => throw new FormulaException("That formula uses an unknown function.")
            };
        }

        private object Lookup(string name)
        {
            var key = name.Trim();
            if (key.Equals("title", StringComparison.OrdinalIgnoreCase) || key.Equals("Name", StringComparison.OrdinalIgnoreCase))
            {
                return title;
            }

            return values.TryGetValue(key, out var value) ? value : "";
        }

        private string ReadString()
        {
            var quote = source[index++];
            var text = new StringBuilder();
            while (index < source.Length && source[index] != quote)
            {
                text.Append(source[index++]);
            }

            Expect(quote);
            return text.ToString();
        }

        private decimal ReadNumber()
        {
            var start = index;
            while (index < source.Length && (char.IsDigit(source[index]) || source[index] == '.'))
            {
                index++;
            }

            if (!decimal.TryParse(source[start..index], NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
            {
                throw new FormulaException("That formula has a bad number.");
            }

            return number;
        }

        private string ReadWord()
        {
            var start = index;
            if (index < source.Length && (char.IsLetter(source[index]) || source[index] == '_'))
            {
                index++;
                while (index < source.Length && (char.IsLetterOrDigit(source[index]) || source[index] == '_'))
                {
                    index++;
                }
            }

            if (start == index)
            {
                throw new FormulaException("That formula is not valid.");
            }

            return source[start..index];
        }

        private string ReadUntil(char end)
        {
            var start = index;
            while (index < source.Length && source[index] != end)
            {
                index++;
            }

            Expect(end);
            return source[start..Math.Max(start, index - 1)];
        }

        private bool Match(string token)
        {
            Skip();
            if (index + token.Length <= source.Length && source.AsSpan(index, token.Length).SequenceEqual(token))
            {
                index += token.Length;
                return true;
            }

            return false;
        }

        private bool MatchWord(string word)
        {
            Skip();
            if (index + word.Length > source.Length)
            {
                return false;
            }

            if (!source.AsSpan(index, word.Length).Equals(word, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var after = index + word.Length;
            if (after < source.Length && (char.IsLetterOrDigit(source[after]) || source[after] == '_'))
            {
                return false;
            }

            index = after;
            return true;
        }

        private void Expect(char value)
        {
            Skip();
            if (index >= source.Length || source[index] != value)
            {
                throw new FormulaException("That formula is not valid.");
            }

            index++;
        }

        private void Skip()
        {
            while (index < source.Length && char.IsWhiteSpace(source[index]))
            {
                index++;
            }
        }

        private static object Arg(IReadOnlyList<object> args, int index) =>
            index < args.Count ? args[index] : "";

        private static bool Same(object left, object right) =>
            string.Equals(Format(left), Format(right), StringComparison.OrdinalIgnoreCase);

        private static bool Truthy(object value) => value switch
        {
            bool flag => flag,
            decimal number => number != 0,
            _ => !string.IsNullOrWhiteSpace(Format(value)) && Format(value) is not ("0" or "false")
        };

        private static decimal Number(object value) =>
            value switch
            {
                decimal number => number,
                bool flag => flag ? 1 : 0,
                _ => decimal.TryParse(Format(value), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0
            };

        private static string Format(object value) => value switch
        {
            bool flag => flag ? "true" : "false",
            decimal number => number.ToString("0.##", CultureInfo.InvariantCulture),
            _ => value?.ToString() ?? ""
        };

        private static string ShiftDate(string value, int days) =>
            DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date.AddDays(days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : "";

        private static decimal DiffDays(string left, string right)
        {
            if (!DateOnly.TryParse(left, CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
                || !DateOnly.TryParse(right, CultureInfo.InvariantCulture, DateTimeStyles.None, out var end))
            {
                return 0;
            }

            return end.DayNumber - start.DayNumber;
        }
    }
}
