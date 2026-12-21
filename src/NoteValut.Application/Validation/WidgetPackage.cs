using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using NoteValut.Application.Common;

namespace NoteValut.Application.Validation;

public sealed record WidgetPackageResult(string? Name, string Source);

public static class WidgetPackage
{
    public const int ZipMaxBytes = 256_000;
    public const int UncompressedMax = 80_000;
    public const int FileCountMax = 24;

    private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        ".js", ".css", ".html", ".htm", ".json"
    };

    private static readonly Regex RenderFn = new(
        @"\bfunction\s+render\s*\(|\brender\s*=",
        RegexOptions.CultureInvariant);

    public static WidgetPackageResult Unpack(Stream zip)
    {
        if (!zip.CanSeek)
        {
            throw new ValidationException("The widget zip could not be read.");
        }

        if (zip.Length <= 0 || zip.Length > ZipMaxBytes)
        {
            throw new ValidationException("A widget zip can be at most 256 KB.");
        }

        Dictionary<string, string> files;
        try
        {
            files = ReadFiles(zip);
        }
        catch (InvalidDataException)
        {
            throw new ValidationException("That file is not a valid widget zip.");
        }

        if (files.Count == 0)
        {
            throw new ValidationException("The widget zip is empty.");
        }

        var manifest = ReadManifest(files);
        var scripts = PickScripts(files, manifest.Entry);
        var css = PickCss(files);
        var html = PickHtml(files);

        if (scripts.Count == 0 && html is null)
        {
            throw new ValidationException("The widget zip needs a .js or .html file.");
        }

        var source = Assemble(scripts, css, html);
        var errors = new List<string>();
        WidgetRules.Source(source, errors);
        ValidationException.ThrowIfAny(errors);
        return new WidgetPackageResult(manifest.Name, source);
    }

    private static Dictionary<string, string> ReadFiles(Stream zip)
    {
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true);
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var total = 0;
        var counted = 0;

        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name) || IsJunk(entry.FullName))
            {
                continue;
            }

            counted++;
            if (counted > FileCountMax)
            {
                throw new ValidationException("A widget zip can hold at most 24 files.");
            }

            var path = SafePath(entry.FullName);
            var extension = Path.GetExtension(path);
            if (!Allowed.Contains(extension))
            {
                throw new ValidationException("A widget zip can only include .js, .css, .html, and .json files.");
            }

            if (entry.Length < 0 || entry.Length > UncompressedMax)
            {
                throw new ValidationException("The unpacked widget is too large.");
            }

            total += (int)entry.Length;
            if (total > UncompressedMax)
            {
                throw new ValidationException("The unpacked widget is too large.");
            }

            using var reader = new StreamReader(entry.Open(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var text = reader.ReadToEnd();
            if (text.Length > UncompressedMax)
            {
                throw new ValidationException("The unpacked widget is too large.");
            }

            files[path] = text;
        }

        return files;
    }

    private static (string? Name, string? Entry) ReadManifest(Dictionary<string, string> files)
    {
        var raw = Find(files, "widget.json") ?? Find(files, "manifest.json");
        if (raw is null)
        {
            return (null, null);
        }

        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new ValidationException("widget.json must be an object.");
            }

            var name = ReadString(doc.RootElement, "name");
            var entry = ReadString(doc.RootElement, "entry");
            if (!string.IsNullOrWhiteSpace(name) && name.Trim().Length > WidgetRules.NameMax)
            {
                throw new ValidationException("Widget name can be at most 80 characters.");
            }

            return (string.IsNullOrWhiteSpace(name) ? null : name.Trim(), string.IsNullOrWhiteSpace(entry) ? null : entry.Trim());
        }
        catch (JsonException)
        {
            throw new ValidationException("widget.json is not valid JSON.");
        }
    }

    private static List<string> PickScripts(Dictionary<string, string> files, string? entry)
    {
        var scripts = files
            .Where(pair => pair.Key.EndsWith(".js", StringComparison.OrdinalIgnoreCase))
            .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (scripts.Count == 0)
        {
            return [];
        }

        string? preferred = null;
        if (!string.IsNullOrWhiteSpace(entry))
        {
            preferred = scripts.Select(pair => pair.Key).FirstOrDefault(path =>
                path.Equals(entry, StringComparison.OrdinalIgnoreCase)
                || Path.GetFileName(path).Equals(Path.GetFileName(entry), StringComparison.OrdinalIgnoreCase));
            if (preferred is null)
            {
                throw new ValidationException("widget.json points to a missing script.");
            }
        }

        preferred ??= scripts.Select(pair => pair.Key).FirstOrDefault(path => Path.GetFileName(path).Equals("widget.js", StringComparison.OrdinalIgnoreCase));
        preferred ??= scripts.Select(pair => pair.Key).FirstOrDefault(path => Path.GetFileName(path).Equals("index.js", StringComparison.OrdinalIgnoreCase));

        var ordered = new List<string>();
        if (preferred is not null)
        {
            ordered.Add(files[preferred]);
        }

        foreach (var script in scripts)
        {
            if (preferred is not null && script.Key.Equals(preferred, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            ordered.Add(script.Value);
        }

        return ordered;
    }

    private static string? PickCss(Dictionary<string, string> files)
    {
        var sheets = files
            .Where(pair => pair.Key.EndsWith(".css", StringComparison.OrdinalIgnoreCase))
            .OrderBy(pair => RankCss(pair.Key))
            .ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .Select(pair => pair.Value.Trim())
            .Where(value => value.Length > 0)
            .ToList();
        return sheets.Count == 0 ? null : string.Join("\n\n", sheets);
    }

    private static string? PickHtml(Dictionary<string, string> files)
    {
        return Find(files, "widget.html")
            ?? Find(files, "index.html")
            ?? files.Where(pair => pair.Key.EndsWith(".html", StringComparison.OrdinalIgnoreCase) || pair.Key.EndsWith(".htm", StringComparison.OrdinalIgnoreCase))
                .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .Select(pair => pair.Value)
                .FirstOrDefault();
    }

    private static string Assemble(IReadOnlyList<string> scripts, string? css, string? html)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(css))
        {
            parts.Add(
                "(function () {\n" +
                "  var css = `" + EscapeTemplate(css) + "`;\n" +
                "  var style = document.createElement(\"style\");\n" +
                "  style.setAttribute(\"data-nv-widget\", \"1\");\n" +
                "  style.textContent = css;\n" +
                "  document.head.appendChild(style);\n" +
                "})();");
        }

        foreach (var script in scripts)
        {
            var trimmed = script.Trim();
            if (trimmed.Length > 0)
            {
                parts.Add(trimmed);
            }
        }

        var combined = string.Join("\n\n", parts);
        if (!RenderFn.IsMatch(combined))
        {
            if (string.IsNullOrWhiteSpace(html))
            {
                throw new ValidationException("The widget zip needs a render(vault) function.");
            }

            parts.Add("function render(vault) {\n  return `" + EscapeTemplate(html.Trim()) + "`;\n}");
            combined = string.Join("\n\n", parts);
        }

        return combined.Trim() + "\n";
    }

    private static string? Find(Dictionary<string, string> files, string fileName) =>
        files.Where(pair => Path.GetFileName(pair.Key).Equals(fileName, StringComparison.OrdinalIgnoreCase))
            .OrderBy(pair => pair.Key.Count(ch => ch is '/' or '\\'))
            .ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .Select(pair => pair.Value)
            .FirstOrDefault();

    private static int RankCss(string path)
    {
        var name = Path.GetFileName(path);
        if (name.Equals("widget.css", StringComparison.OrdinalIgnoreCase)) return 0;
        if (name.Equals("styles.css", StringComparison.OrdinalIgnoreCase)) return 1;
        return 2;
    }

    private static string SafePath(string fullName)
    {
        var value = fullName.Replace('\\', '/').Trim();
        if (value.StartsWith('/') || value.Contains(':') || value.Split('/').Any(part => part is ".." or "."))
        {
            throw new ValidationException("The widget zip contains an unsafe path.");
        }

        return value;
    }

    private static bool IsJunk(string fullName)
    {
        var value = fullName.Replace('\\', '/');
        return value.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)
            || value.EndsWith("/.DS_Store", StringComparison.OrdinalIgnoreCase)
            || Path.GetFileName(value).Equals(".DS_Store", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ReadString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string EscapeTemplate(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("`", "\\`", StringComparison.Ordinal)
            .Replace("${", "\\${", StringComparison.Ordinal);
}
