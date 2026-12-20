using System.Globalization;
using System.Text.Json;

namespace NoteValut.Web.Localization;

public static class Catalog
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    private static readonly Dictionary<string, Dictionary<string, string>> Texts = Load("ui");
    private static readonly Dictionary<string, Dictionary<string, string>> Errors = Load("errors");

    public static string Text(string lang, string key)
    {
        lang = lang == "sk" ? "sk" : "en";
        if (Texts[lang].TryGetValue(key, out var value))
        {
            return value;
        }

        return Texts["en"].TryGetValue(key, out var fallback) ? fallback : key;
    }

    public static string Error(string lang, string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return Text(lang, "error.generic");
        }

        lang = lang == "sk" ? "sk" : "en";
        if (lang == "en")
        {
            return message;
        }

        if (Errors[lang].TryGetValue(message, out var exact))
        {
            return exact;
        }

        var parts = message.Split(". ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length > 1)
        {
            return string.Join(" ", parts.Select(part =>
            {
                var sentence = part.EndsWith('.') ? part : part + ".";
                return Errors[lang].TryGetValue(sentence, out var translated) ? translated : Error(lang, sentence);
            }));
        }

        if (message.StartsWith("Tag “", StringComparison.Ordinal) && message.Contains("can be at most", StringComparison.Ordinal))
        {
            var start = message.IndexOf('“') + 1;
            var end = message.IndexOf('”');
            if (start > 0 && end > start)
            {
                return $"Štítok „{message[start..end]}“ môže mať najviac 40 znakov.";
            }
        }

        if (message.StartsWith("Cannot move task from ", StringComparison.Ordinal) && message.EndsWith(".", StringComparison.Ordinal))
        {
            var body = message["Cannot move task from ".Length..^1];
            var split = body.Split(" to ", 2, StringSplitOptions.None);
            if (split.Length == 2)
            {
                return $"Úlohu nie je možné presunúť zo stavu {StatusName(split[0])} do stavu {StatusName(split[1])}.";
            }
        }

        return message;
    }

    public static IReadOnlyDictionary<string, string> All(string lang) => Texts[lang == "sk" ? "sk" : "en"];

    public static IReadOnlyDictionary<string, string> ErrorMap(string lang) =>
        lang == "sk" ? Errors["sk"] : new Dictionary<string, string>();

    private static Dictionary<string, Dictionary<string, string>> Load(string kind)
    {
        return new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal)
        {
            ["en"] = Read(kind, "en"),
            ["sk"] = Read(kind, "sk")
        };
    }

    private static Dictionary<string, string> Read(string kind, string lang)
    {
        var name = $"NoteValut.Web.Localization.{kind}.{lang}.json";
        using var stream = typeof(Catalog).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing localization resource {name}.");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream, Json)
            ?? new Dictionary<string, string>(StringComparer.Ordinal);
    }

    public static string CurrentLang() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "sk" ? "sk" : "en";

    private static string StatusName(string status) => status switch
    {
        "Todo" => "na rade",
        "InProgress" => "prebieha",
        "Done" => "hotovo",
        _ => status
    };
}
