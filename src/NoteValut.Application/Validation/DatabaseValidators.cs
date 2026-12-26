using FluentValidation;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;

namespace NoteValut.Application.Validation;

public static class DatabaseRules
{
    public static readonly string[] Views = ["table", "board", "gallery", "calendar", "list", "timeline", "form", "chart"];
    public static readonly string[] Kinds =
    [
        "text", "number", "select", "date", "checkbox", "multi", "url", "file", "relation", "rollup",
        "formula", "status", "person", "created", "edited"
    ];
    public static readonly string[] ComputedKinds = ["rollup", "formula", "created", "edited"];
    public static readonly string[] RollupOps = ["count", "sum", "avg", "min", "max", "show"];
    public static readonly string[] Covers = ["sand", "ink", "moss", "clay", "night"];

    public static string RequireTitle(string? title) => title?.Trim() ?? "";

    public static string NormalizeView(string? view)
    {
        var value = view?.Trim().ToLowerInvariant() ?? "table";
        return Views.Contains(value) ? value : "table";
    }

    public static string NormalizeKind(string? kind)
    {
        var value = kind?.Trim().ToLowerInvariant() ?? "text";
        return Kinds.Contains(value) ? value : "text";
    }

    public static string? NormalizeIcon(string? icon)
    {
        var value = icon?.Trim();
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (value.StartsWith(NoteAppearance.IconPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var name = NoteAppearance.IconName(NoteAppearance.IconPrefix + value[NoteAppearance.IconPrefix.Length..].Trim().ToLowerInvariant());
            if (name is null)
            {
                throw new NoteValut.Application.Common.ValidationException("That page icon is not valid.");
            }

            return NoteAppearance.IconPrefix + name;
        }

        if (value.Length > 8 || value.Contains('<') || value.Contains('>'))
        {
            throw new NoteValut.Application.Common.ValidationException("That page icon is not valid.");
        }

        return value;
    }

    public static string? NormalizeCover(string? cover)
    {
        var value = cover?.Trim();
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var fileId = NoteAppearance.CoverFileId(value);
        if (fileId is Guid id)
        {
            return NoteAppearance.CoverFile(id);
        }

        value = value.ToLowerInvariant();
        if (!Covers.Contains(value))
        {
            throw new NoteValut.Application.Common.ValidationException("Choose a cover for this page.");
        }

        return value;
    }
}

public sealed class CreateDatabaseRequestValidator : AbstractValidator<CreateDatabaseRequest>
{
    public CreateDatabaseRequestValidator()
    {
        RuleFor(request => request.Title)
            .Must(title => !string.IsNullOrWhiteSpace(title))
            .WithMessage("Title is required.")
            .Must(title => string.IsNullOrWhiteSpace(title) || title.Trim().Length <= PlannerRules.TitleMax)
            .WithMessage($"Title can be at most {PlannerRules.TitleMax} characters.");
    }
}

public sealed class SaveDatabaseRequestValidator : AbstractValidator<SaveDatabaseRequest>
{
    public SaveDatabaseRequestValidator()
    {
        RuleFor(request => request.Title)
            .Must(title => !string.IsNullOrWhiteSpace(title))
            .WithMessage("Title is required.")
            .Must(title => string.IsNullOrWhiteSpace(title) || title.Trim().Length <= PlannerRules.TitleMax)
            .WithMessage($"Title can be at most {PlannerRules.TitleMax} characters.");
        RuleFor(request => request.View)
            .Must(view => DatabaseRules.Views.Contains(DatabaseRules.NormalizeView(view)))
            .WithMessage("Choose a database view.");
    }
}

public sealed class SaveDatabasePropertyRequestValidator : AbstractValidator<SaveDatabasePropertyRequest>
{
    public SaveDatabasePropertyRequestValidator()
    {
        RuleFor(request => request.Name)
            .Must(name => !string.IsNullOrWhiteSpace(name))
            .WithMessage("A property needs a name.")
            .Must(name => string.IsNullOrWhiteSpace(name) || name.Trim().Length <= 40)
            .WithMessage("A property name can be at most 40 characters.");
        RuleFor(request => request.Kind)
            .Must(kind => DatabaseRules.Kinds.Contains(DatabaseRules.NormalizeKind(kind)))
            .WithMessage("Choose a property type.");
    }
}

public sealed class SaveDatabaseRowRequestValidator : AbstractValidator<SaveDatabaseRowRequest>
{
    public SaveDatabaseRowRequestValidator()
    {
        RuleFor(request => request.Title)
            .Must(title => !string.IsNullOrWhiteSpace(title))
            .When(request => request.TemplateId is null)
            .WithMessage("A row needs a name.");
        RuleFor(request => request.Title)
            .Must(title => string.IsNullOrWhiteSpace(title) || title.Trim().Length <= PlannerRules.TitleMax)
            .WithMessage($"Title can be at most {PlannerRules.TitleMax} characters.");
    }
}
