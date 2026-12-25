using System.Reflection;
using System.Text.Json;

namespace NoteValut.Admin.Localization;

public static class AdminCatalog
{
    private static readonly Dictionary<string, Dictionary<string, string>> Maps = Load();

    public static string Text(string lang, string key)
    {
        var chosen = lang == "en" ? "en" : "sk";
        if (Maps[chosen].TryGetValue(key, out var value))
        {
            return value;
        }

        return Maps["en"].TryGetValue(key, out var fallback) ? fallback : key;
    }

    private static Dictionary<string, Dictionary<string, string>> Load()
    {
        return new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal)
        {
            ["sk"] = Read("ui.sk.json"),
            ["en"] = Read("ui.en.json")
        };
    }

    private static Dictionary<string, string> Read(string name)
    {
        var assembly = typeof(AdminCatalog).Assembly;
        using var stream = assembly.GetManifestResourceStream("NoteValut.Admin.Localization." + name)
            ?? throw new InvalidOperationException("Missing admin localization " + name);
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
            ?? new Dictionary<string, string>(StringComparer.Ordinal);
    }
}
