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
    public const int EventRangeDaysMax = 366;
    public const int NestingMax = 8;

    public static string RequireTitle(string? title, string label, List<string> errors)
    {
        var value = title?.Trim() ?? "";
        if (value.Length == 0)
        {
            errors.Add($"{label} is required.");
        }
        else if (value.Length > TitleMax)
        {
            errors.Add($"{label} can be at most {TitleMax} characters.");
        }

        return value;
    }

    public static string? OptionalDescription(string? description, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return null;
        }

        var value = description.Trim();
        if (value.Length > DescriptionMax)
        {
            errors.Add($"Description can be at most {DescriptionMax} characters.");
        }

        return value;
    }

    public static string RequireFolderName(string? name, List<string> errors)
    {
        var value = name?.Trim() ?? "";
        if (value.Length == 0)
        {
            errors.Add("Folder name is required.");
        }
        else if (value.Length > FolderNameMax)
        {
            errors.Add($"Folder name can be at most {FolderNameMax} characters.");
        }

        return value;
    }

    public static string NoteTitle(string? title, List<string> errors)
    {
        var value = string.IsNullOrWhiteSpace(title) ? "Untitled" : title.Trim();
        if (value.Length > TitleMax)
        {
            errors.Add($"Page title can be at most {TitleMax} characters.");
        }

        return value;
    }

    public static IReadOnlyList<string> NormalizeTags(IReadOnlyList<string>? tags, List<string> errors)
    {
        if (tags is null || tags.Count == 0)
        {
            return [];
        }

        var names = tags
            .Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Select(tag => tag.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (names.Count > TagCountMax)
        {
            errors.Add($"You can add at most {TagCountMax} tags.");
        }

        foreach (var name in names)
        {
            if (name.Length > TagNameMax)
            {
                errors.Add($"Tag “{name}” can be at most {TagNameMax} characters.");
            }
        }

        return names;
    }

    public static void ValidateBlocks(IReadOnlyList<SaveNoteBlockRequest>? blocks, List<string> errors)
    {
        if (blocks is null || blocks.Count == 0)
        {
            return;
        }

        if (blocks.Count > NoteBlockMax)
        {
            errors.Add($"A page can have at most {NoteBlockMax} blocks.");
        }

        foreach (var block in blocks)
        {
            if (!Enum.IsDefined(block.Kind))
            {
                errors.Add("A block has an unknown type.");
            }

            if ((block.Text?.Length ?? 0) > NoteBlockTextMax)
            {
                errors.Add($"A block can be at most {NoteBlockTextMax} characters.");
            }
        }
    }

    public static string? ValidateContent(string? content, List<string> errors)
    {
        if (content is null)
        {
            return null;
        }

        if (content.Length > NoteContentMax)
        {
            errors.Add($"A page can be at most {NoteContentMax} characters.");
        }

        return content;
    }

    public static void ValidateEventTimes(DateTimeOffset start, DateTimeOffset end, List<string> errors)
    {
        if (end <= start)
        {
            errors.Add("Event end must be after start.");
        }
        else if (end - start > TimeSpan.FromDays(EventRangeDaysMax))
        {
            errors.Add($"An event can last at most {EventRangeDaysMax} days.");
        }
    }

    public static void ValidateEventRange(DateTimeOffset from, DateTimeOffset to, List<string> errors)
    {
        if (to <= from)
        {
            errors.Add("The end of the range must be after the start.");
        }
        else if (to - from > TimeSpan.FromDays(EventRangeDaysMax))
        {
            errors.Add($"Choose a range of at most {EventRangeDaysMax} days.");
        }
    }

    public static string? NormalizeSearch(string? term, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(term))
        {
            return null;
        }

        var value = term.Trim();
        if (value.Length > SearchMax)
        {
            errors.Add($"Search can be at most {SearchMax} characters.");
        }

        return value;
    }

    public static void ValidatePriority(TaskPriority priority, List<string> errors)
    {
        if (!Enum.IsDefined(priority))
        {
            errors.Add("Priority must be low, medium, or high.");
        }
    }

    public static void ValidateStatus(WorkStatus status, List<string> errors)
    {
        if (!Enum.IsDefined(status))
        {
            errors.Add("Status must be todo, in progress, or done.");
        }
    }

    public static void ValidateFolderKind(FolderKind kind, List<string> errors)
    {
        if (!Enum.IsDefined(kind))
        {
            errors.Add("Folder kind is not valid.");
        }
    }

    public static void ValidateCapture(CaptureRequest request, List<string> errors)
    {
        var kind = request.Kind?.Trim().ToLowerInvariant() ?? "";
        if (kind is not ("task" or "event" or "note"))
        {
            errors.Add("Create a task, event, or page.");
        }

        RequireTitle(request.Title, "Title", errors);
        OptionalDescription(request.Description, errors);
        ValidatePriority(request.Priority, errors);

        if (kind == "event")
        {
            var start = request.Start ?? DateTimeOffset.Now;
            var end = request.End ?? start.AddHours(1);
            ValidateEventTimes(start, end, errors);
        }
    }

    public static void Ensure(List<string> errors) => ValidationException.ThrowIfAny(errors);
}
