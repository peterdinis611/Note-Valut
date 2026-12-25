using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Enums;

namespace NoteValut.Application.Validation;

public static class PlannerRules
{
    public const int TitleMax = 200;
    public const int DescriptionMax = 4000;
    public const int FolderNameMax = 80;
    public const int TagNameMax = 40;
    public const int TagCountMax = 12;
    public const int SearchMax = 120;
    public const int NoteBlockMax = 200;
    public const int NoteBlockTextMax = 8000;
    public const int NoteContentMax = 100_000;
    public const int TemplateSummaryMax = 240;
    public const int TemplateCountMax = 40;
    public const int EventRangeDaysMax = 366;
    public const int NestingMax = 8;
    public const int DestinationMax = 80;
    public const int TripDaysMax = 45;
    public const int TripCountMax = 80;
    public const int StopPlaceMax = 120;
    public const int StopDetailMax = 400;
    public const int StopCountMax = 80;
    public const int PackLabelMax = 80;
    public const int PackCountMax = 60;
    public const int NoteRevisionMax = 40;
    public const int DatabaseCountMax = 40;
    public const int DatabasePropertyMax = 24;
    public const int DatabaseRowMax = 200;
    public const int DatabaseValueMax = 800;
    public const int NoteCommentMax = 500;
    public const int SyncedBlockMax = 40;
    public const int NoteIconMax = 48;
    public const int NoteCoverMax = 48;

    public static string RequireTitle(string? title) => title?.Trim() ?? "";

    public static string? OptionalDescription(string? description) =>
        string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    public static string RequireFolderName(string? name) => name?.Trim() ?? "";

    public static readonly string[] TagColors =
    [
        "#5b8def",
        "#3dba7a",
        "#9a3412",
        "#c27a3a",
        "#0f7b6c",
        "#8a4b2f",
        "#2eaadc"
    ];

    public static string RequireTagName(string? name)
    {
        var trimmed = name?.Trim() ?? "";
        return trimmed.StartsWith('#') ? trimmed[1..].Trim() : trimmed;
    }

    public static bool TagColorIsValid(string? color)
    {
        if (string.IsNullOrWhiteSpace(color))
        {
            return true;
        }

        var value = color.Trim();
        if (value.Length is not (4 or 7) || value[0] != '#')
        {
            return false;
        }

        for (var i = 1; i < value.Length; i++)
        {
            if (!Uri.IsHexDigit(value[i]))
            {
                return false;
            }
        }

        return true;
    }

    public static string NormalizeTagColor(string? color, IReadOnlyCollection<string> used)
    {
        if (!string.IsNullOrWhiteSpace(color))
        {
            var value = color.Trim();
            if (value.Length == 4)
            {
                return $"#{value[1]}{value[1]}{value[2]}{value[2]}{value[3]}{value[3]}".ToLowerInvariant();
            }

            return value.ToLowerInvariant();
        }

        var taken = used.Select(item => item.Trim().ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        return TagColors.FirstOrDefault(item => !taken.Contains(item)) ?? TagColors[used.Count % TagColors.Length];
    }

    public static string NoteTitle(string? title) =>
        string.IsNullOrWhiteSpace(title) ? "Untitled" : title.Trim();

    public static IReadOnlyList<string> NormalizeTags(IReadOnlyList<string>? tags)
    {
        if (tags is null || tags.Count == 0)
        {
            return [];
        }

        return tags
            .Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Select(tag => tag.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static string? ValidateContent(string? content) => content;

    public static string? NormalizeSearch(string? term)
    {
        if (string.IsNullOrWhiteSpace(term))
        {
            return null;
        }

        var clean = term.Replace("\0", string.Empty, StringComparison.Ordinal).Trim();
        if (clean.Length == 0)
        {
            return null;
        }

        return clean.Length <= SearchMax ? clean : clean[..SearchMax];
    }

    public static void Ensure(List<string> errors) => ValidationException.ThrowIfAny(errors);

    public static bool TagsAreValid(IReadOnlyList<string>? tags, out string? error)
    {
        error = null;
        var names = NormalizeTags(tags);
        if (names.Count > TagCountMax)
        {
            error = $"You can add at most {TagCountMax} tags.";
            return false;
        }

        foreach (var name in names)
        {
            if (name.Length > TagNameMax)
            {
                error = $"Tag “{name}” can be at most {TagNameMax} characters.";
                return false;
            }
        }

        return true;
    }

    public static bool BlocksAreValid(IReadOnlyList<SaveNoteBlockRequest>? blocks, out string? error)
    {
        error = null;
        if (blocks is null || blocks.Count == 0)
        {
            return true;
        }

        if (blocks.Count > NoteBlockMax)
        {
            error = $"A page can have at most {NoteBlockMax} blocks.";
            return false;
        }

        foreach (var block in blocks)
        {
            if (!Enum.IsDefined(block.Kind))
            {
                error = "A block has an unknown type.";
                return false;
            }

            if ((block.Text?.Length ?? 0) > NoteBlockTextMax)
            {
                error = $"A block can be at most {NoteBlockTextMax} characters.";
                return false;
            }
        }

        return true;
    }

    public static bool EventTimesAreValid(DateTimeOffset start, DateTimeOffset end, out string? error)
    {
        error = null;
        if (end <= start)
        {
            error = "Event end must be after start.";
            return false;
        }

        if (end - start > TimeSpan.FromDays(EventRangeDaysMax))
        {
            error = $"An event can last at most {EventRangeDaysMax} days.";
            return false;
        }

        return true;
    }

    public static bool EventRangeIsValid(DateTimeOffset from, DateTimeOffset to, out string? error)
    {
        error = null;
        if (to <= from)
        {
            error = "The end of the range must be after the start.";
            return false;
        }

        if (to - from > TimeSpan.FromDays(EventRangeDaysMax))
        {
            error = $"Choose a range of at most {EventRangeDaysMax} days.";
            return false;
        }

        return true;
    }
}
