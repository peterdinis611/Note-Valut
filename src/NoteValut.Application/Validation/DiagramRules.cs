using System.Text.Json;
using NoteValut.Application.Common;

namespace NoteValut.Application.Validation;

public static class DiagramRules
{
    public const int GraphMax = 800_000;
    public const int NodeMax = 80;
    public const int EdgeMax = 160;
    public const int LabelMax = 80;
    public const int StrokeMax = 240;
    public const int PointMax = 800;

    public const string StarterGraph =
        """{"nodes":[],"edges":[],"strokes":[],"viewport":{"x":24,"y":24,"zoom":1}}""";

    public const string FlowGraph =
        """{"nodes":[{"id":"start","type":"start","position":{"x":72,"y":168},"data":{"label":"Start","tone":"work"}},{"id":"step","type":"step","position":{"x":292,"y":160},"data":{"label":"Do the work","tone":"plain"}},{"id":"end","type":"end","position":{"x":552,"y":168},"data":{"label":"Done","tone":"health"}}],"edges":[{"id":"e1","source":"start","target":"step"},{"id":"e2","source":"step","target":"end"}],"viewport":{"x":24,"y":24,"zoom":1}}""";

    public const string BranchGraph =
        """{"nodes":[{"id":"start","type":"start","position":{"x":64,"y":196},"data":{"label":"Start","tone":"work"}},{"id":"ask","type":"decision","position":{"x":284,"y":188},"data":{"label":"Ready?","tone":"warn"}},{"id":"yes","type":"step","position":{"x":532,"y":88},"data":{"label":"Ship it","tone":"health"}},{"id":"no","type":"note","position":{"x":532,"y":292},"data":{"label":"Fix the gap","tone":"plain"}},{"id":"end","type":"end","position":{"x":780,"y":88},"data":{"label":"Done","tone":"health"}}],"edges":[{"id":"e1","source":"start","target":"ask"},{"id":"e2","source":"ask","target":"yes","label":"Yes"},{"id":"e3","source":"ask","target":"no","label":"No"},{"id":"e4","source":"yes","target":"end"}],"viewport":{"x":24,"y":24,"zoom":1}}""";

    public static string GraphFor(string? template) => template?.Trim().ToLowerInvariant() switch
    {
        "flow" => FlowGraph,
        "branch" => BranchGraph,
        _ => StarterGraph
    };

    public static string Title(string? title, List<string> errors)
    {
        var value = string.IsNullOrWhiteSpace(title) ? "Untitled" : title.Trim();
        if (value.Length > PlannerRules.TitleMax)
        {
            errors.Add($"Diagram title can be at most {PlannerRules.TitleMax} characters.");
        }

        return value;
    }

    public static string Graph(string? graph, List<string> errors)
    {
        var value = string.IsNullOrWhiteSpace(graph) ? StarterGraph : graph.Trim();
        if (value.Length > GraphMax)
        {
            errors.Add($"A diagram can be at most {GraphMax} characters.");
            return value;
        }

        try
        {
            using var doc = JsonDocument.Parse(value);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                errors.Add("The diagram graph must be an object.");
                return value;
            }

            var nodes = ReadArray(doc.RootElement, "nodes", errors);
            var edges = ReadArray(doc.RootElement, "edges", errors);
            ReadStrokes(doc.RootElement, errors);
            if (nodes > NodeMax)
            {
                errors.Add($"A diagram can have at most {NodeMax} steps.");
            }

            if (edges > EdgeMax)
            {
                errors.Add($"A diagram can have at most {EdgeMax} connections.");
            }
        }
        catch (JsonException)
        {
            errors.Add("The diagram graph is not valid JSON.");
        }

        return value;
    }

    public static (int Nodes, int Edges) Counts(string graph)
    {
        try
        {
            using var doc = JsonDocument.Parse(graph);
            var nodes = doc.RootElement.TryGetProperty("nodes", out var nodeEl) && nodeEl.ValueKind == JsonValueKind.Array
                ? nodeEl.GetArrayLength()
                : 0;
            var edges = doc.RootElement.TryGetProperty("edges", out var edgeEl) && edgeEl.ValueKind == JsonValueKind.Array
                ? edgeEl.GetArrayLength()
                : 0;
            return (nodes, edges);
        }
        catch (JsonException)
        {
            return (0, 0);
        }
    }

    public static string Preview(string graph)
    {
        var (nodes, edges) = Counts(graph);
        var strokes = StrokeCount(graph);
        if (nodes == 0 && edges == 0 && strokes > 0)
        {
            return strokes == 1 ? "1 stroke" : $"{strokes} strokes";
        }

        var steps = nodes == 1 ? "1 step" : $"{nodes} steps";
        var links = edges == 1 ? "1 link" : $"{edges} links";
        return strokes == 0 ? $"{steps} · {links}" : $"{steps} · {links} · {strokes} strokes";
    }

    public static int StrokeCount(string graph)
    {
        try
        {
            using var doc = JsonDocument.Parse(graph);
            return doc.RootElement.TryGetProperty("strokes", out var strokes) && strokes.ValueKind == JsonValueKind.Array
                ? strokes.GetArrayLength()
                : 0;
        }
        catch (JsonException)
        {
            return 0;
        }
    }

    private static int ReadArray(JsonElement root, string name, List<string> errors)
    {
        if (!root.TryGetProperty(name, out var value))
        {
            return 0;
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            errors.Add($"Diagram {name} must be a list.");
            return 0;
        }

        return value.GetArrayLength();
    }

    private static void ReadStrokes(JsonElement root, List<string> errors)
    {
        if (!root.TryGetProperty("strokes", out var strokes))
        {
            return;
        }

        if (strokes.ValueKind != JsonValueKind.Array)
        {
            errors.Add("Diagram strokes must be a list.");
            return;
        }

        if (strokes.GetArrayLength() > StrokeMax)
        {
            errors.Add($"A diagram can have at most {StrokeMax} strokes.");
            return;
        }

        foreach (var stroke in strokes.EnumerateArray())
        {
            if (stroke.ValueKind != JsonValueKind.Object)
            {
                errors.Add("Each diagram stroke must be an object.");
                return;
            }

            if (stroke.TryGetProperty("color", out var color)
                && color.ValueKind == JsonValueKind.String
                && color.GetString() is not ("ink" or "work" or "health" or "warn"))
            {
                errors.Add("Diagram stroke color is not valid.");
                return;
            }

            if (stroke.TryGetProperty("width", out var width)
                && (width.ValueKind != JsonValueKind.Number || width.GetDouble() is < 1 or > 16))
            {
                errors.Add("Diagram stroke width must be between 1 and 16.");
                return;
            }

            if (!stroke.TryGetProperty("points", out var points) || points.ValueKind != JsonValueKind.Array)
            {
                errors.Add("Diagram stroke points must be a list.");
                return;
            }

            var count = points.GetArrayLength();
            if (count is < 1 or > PointMax)
            {
                errors.Add($"A diagram stroke can have at most {PointMax} points.");
                return;
            }

            foreach (var point in points.EnumerateArray())
            {
                if (!TryPoint(point))
                {
                    errors.Add("Diagram stroke points must be coordinates.");
                    return;
                }
            }
        }
    }

    private static bool TryPoint(JsonElement point)
    {
        if (point.ValueKind == JsonValueKind.Array && point.GetArrayLength() >= 2)
        {
            return IsCoord(point[0]) && IsCoord(point[1]);
        }

        return point.ValueKind == JsonValueKind.Object
            && point.TryGetProperty("x", out var x)
            && point.TryGetProperty("y", out var y)
            && IsCoord(x)
            && IsCoord(y);
    }

    private static bool IsCoord(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number
        && value.TryGetDouble(out var number)
        && double.IsFinite(number)
        && number is >= -20000 and <= 20000;
}
