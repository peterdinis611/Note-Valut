using FluentValidation;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;

namespace NoteValut.Application.Validation;

public sealed class CreateTaskRequestValidator : AbstractValidator<CreateTaskRequest>
{
    public CreateTaskRequestValidator()
    {
        RuleFor(request => request.Title)
            .Must(title => !string.IsNullOrWhiteSpace(title))
            .WithMessage("Title is required.")
            .Must(title => string.IsNullOrWhiteSpace(title) || title.Trim().Length <= PlannerRules.TitleMax)
            .WithMessage($"Title can be at most {PlannerRules.TitleMax} characters.");
        RuleFor(request => request.Description)
            .Must(description => string.IsNullOrWhiteSpace(description) || description.Trim().Length <= PlannerRules.DescriptionMax)
            .WithMessage($"Description can be at most {PlannerRules.DescriptionMax} characters.");
        RuleFor(request => request.Tags)
            .Must(tags => PlannerRules.TagsAreValid(tags, out _))
            .WithMessage(request =>
            {
                PlannerRules.TagsAreValid(request.Tags, out var error);
                return error ?? "Tags are not valid.";
            });
        RuleFor(request => request.Priority)
            .Must(priority => Enum.IsDefined(priority))
            .WithMessage("Priority must be low, medium, or high.");
    }
}

public sealed class UpdateTaskRequestValidator : AbstractValidator<UpdateTaskRequest>
{
    public UpdateTaskRequestValidator()
    {
        RuleFor(request => request.Title)
            .Must(title => !string.IsNullOrWhiteSpace(title))
            .WithMessage("Title is required.")
            .Must(title => string.IsNullOrWhiteSpace(title) || title.Trim().Length <= PlannerRules.TitleMax)
            .WithMessage($"Title can be at most {PlannerRules.TitleMax} characters.");
        RuleFor(request => request.Description)
            .Must(description => string.IsNullOrWhiteSpace(description) || description.Trim().Length <= PlannerRules.DescriptionMax)
            .WithMessage($"Description can be at most {PlannerRules.DescriptionMax} characters.");
        RuleFor(request => request.Priority)
            .Must(priority => Enum.IsDefined(priority))
            .WithMessage("Priority must be low, medium, or high.");
    }
}

public sealed class LogClockifyRequestValidator : AbstractValidator<LogClockifyRequest>
{
    public LogClockifyRequestValidator()
    {
        RuleFor(request => request.Minutes)
            .InclusiveBetween(1, 1440)
            .WithMessage("Log between 1 and 1440 minutes.");
    }
}

public sealed class CreateEventRequestValidator : AbstractValidator<CreateEventRequest>
{
    public CreateEventRequestValidator()
    {
        RuleFor(request => request.Title)
            .Must(title => !string.IsNullOrWhiteSpace(title))
            .WithMessage("Title is required.")
            .Must(title => string.IsNullOrWhiteSpace(title) || title.Trim().Length <= PlannerRules.TitleMax)
            .WithMessage($"Title can be at most {PlannerRules.TitleMax} characters.");
        RuleFor(request => request.Description)
            .Must(description => string.IsNullOrWhiteSpace(description) || description.Trim().Length <= PlannerRules.DescriptionMax)
            .WithMessage($"Description can be at most {PlannerRules.DescriptionMax} characters.");
        RuleFor(request => request.Tags)
            .Must(tags => PlannerRules.TagsAreValid(tags, out _))
            .WithMessage(request =>
            {
                PlannerRules.TagsAreValid(request.Tags, out var error);
                return error ?? "Tags are not valid.";
            });
        RuleFor(request => request)
            .Must(request => PlannerRules.EventTimesAreValid(request.Start, request.End, out _))
            .WithMessage(request =>
            {
                PlannerRules.EventTimesAreValid(request.Start, request.End, out var error);
                return error ?? "Event times are not valid.";
            });
    }
}

public sealed class UpdateEventRequestValidator : AbstractValidator<UpdateEventRequest>
{
    public UpdateEventRequestValidator()
    {
        RuleFor(request => request.Title)
            .Must(title => !string.IsNullOrWhiteSpace(title))
            .WithMessage("Title is required.")
            .Must(title => string.IsNullOrWhiteSpace(title) || title.Trim().Length <= PlannerRules.TitleMax)
            .WithMessage($"Title can be at most {PlannerRules.TitleMax} characters.");
        RuleFor(request => request.Description)
            .Must(description => string.IsNullOrWhiteSpace(description) || description.Trim().Length <= PlannerRules.DescriptionMax)
            .WithMessage($"Description can be at most {PlannerRules.DescriptionMax} characters.");
        RuleFor(request => request.Tags)
            .Must(tags => tags is null || PlannerRules.TagsAreValid(tags, out _))
            .WithMessage(request =>
            {
                PlannerRules.TagsAreValid(request.Tags, out var error);
                return error ?? "Tags are not valid.";
            });
        RuleFor(request => request)
            .Must(request => PlannerRules.EventTimesAreValid(request.Start, request.End, out _))
            .WithMessage(request =>
            {
                PlannerRules.EventTimesAreValid(request.Start, request.End, out var error);
                return error ?? "Event times are not valid.";
            });
    }
}

public sealed class CreateNoteRequestValidator : AbstractValidator<CreateNoteRequest>
{
    public CreateNoteRequestValidator()
    {
        RuleFor(request => request.Title)
            .Must(title => PlannerRules.NoteTitle(title).Length <= PlannerRules.TitleMax)
            .WithMessage($"Page title can be at most {PlannerRules.TitleMax} characters.");
        RuleFor(request => request.Content)
            .Must(content => content is null || content.Length <= PlannerRules.NoteContentMax)
            .WithMessage($"A page can be at most {PlannerRules.NoteContentMax} characters.");
    }
}

public sealed class CreateTemplateRequestValidator : AbstractValidator<CreateTemplateRequest>
{
    public CreateTemplateRequestValidator()
    {
        RuleFor(request => request.Title)
            .Must(title => PlannerRules.NoteTitle(title).Length <= PlannerRules.TitleMax)
            .WithMessage($"Template title can be at most {PlannerRules.TitleMax} characters.");
        RuleFor(request => request.Summary)
            .Must(summary => string.IsNullOrWhiteSpace(summary) || summary.Trim().Length <= PlannerRules.TemplateSummaryMax)
            .WithMessage($"Template summary can be at most {PlannerRules.TemplateSummaryMax} characters.");
        RuleFor(request => request.Content)
            .Must(content => content is null || content.Length <= PlannerRules.NoteContentMax)
            .WithMessage($"A template can be at most {PlannerRules.NoteContentMax} characters.");
        RuleFor(request => request.FromPreset)
            .Must(key => string.IsNullOrWhiteSpace(key) || TemplateCatalog.Find(key) is not null)
            .WithMessage("That built-in template is gone.");
    }
}

public sealed class SaveTemplateRequestValidator : AbstractValidator<SaveTemplateRequest>
{
    public SaveTemplateRequestValidator()
    {
        RuleFor(request => request.Title)
            .Must(title => PlannerRules.NoteTitle(title).Length <= PlannerRules.TitleMax)
            .WithMessage($"Template title can be at most {PlannerRules.TitleMax} characters.");
        RuleFor(request => request.Summary)
            .Must(summary => string.IsNullOrWhiteSpace(summary) || summary.Trim().Length <= PlannerRules.TemplateSummaryMax)
            .WithMessage($"Template summary can be at most {PlannerRules.TemplateSummaryMax} characters.");
        RuleFor(request => request.Content)
            .Must(content => content is null || content.Length <= PlannerRules.NoteContentMax)
            .WithMessage($"A template can be at most {PlannerRules.NoteContentMax} characters.");
    }
}

public sealed class TemplateQueryValidator : AbstractValidator<TemplateQuery>
{
    public TemplateQueryValidator()
    {
        RuleFor(query => query.Search).SearchTerm();
        RuleFor(query => query.Limit).InclusiveBetween(1, 80);
        RuleFor(query => query.Page).InclusiveBetween(1, 10_000);
        RuleFor(query => query.PageSize).InclusiveBetween(1, 80);
    }
}

public sealed class SaveNoteRequestValidator : AbstractValidator<SaveNoteRequest>
{
    public SaveNoteRequestValidator()
    {
        RuleFor(request => request.Title)
            .Must(title => PlannerRules.NoteTitle(title).Length <= PlannerRules.TitleMax)
            .WithMessage($"Page title can be at most {PlannerRules.TitleMax} characters.");
        RuleFor(request => request.Blocks)
            .Must(blocks => PlannerRules.BlocksAreValid(blocks, out _))
            .WithMessage(request =>
            {
                PlannerRules.BlocksAreValid(request.Blocks, out var error);
                return error ?? "A block is not valid.";
            });
        RuleFor(request => request.Content)
            .Must(content => content is null || content.Length <= PlannerRules.NoteContentMax)
            .WithMessage($"A page can be at most {PlannerRules.NoteContentMax} characters.");
    }
}

public sealed class CreateTagRequestValidator : AbstractValidator<CreateTagRequest>
{
    public CreateTagRequestValidator()
    {
        RuleFor(request => request.Name)
            .Must(name => PlannerRules.RequireTagName(name).Length > 0)
            .WithMessage("Tag name is required.")
            .Must(name =>
            {
                var value = PlannerRules.RequireTagName(name);
                return value.Length == 0 || value.Length <= PlannerRules.TagNameMax;
            })
            .WithMessage($"Tag name can be at most {PlannerRules.TagNameMax} characters.");
        RuleFor(request => request.Color)
            .Must(PlannerRules.TagColorIsValid)
            .WithMessage("Tag color is not valid.");
    }
}

public sealed class CreateFolderRequestValidator : AbstractValidator<CreateFolderRequest>
{
    public CreateFolderRequestValidator()
    {
        RuleFor(request => request.Name)
            .Must(name => !string.IsNullOrWhiteSpace(name))
            .WithMessage("Folder name is required.")
            .Must(name => string.IsNullOrWhiteSpace(name) || name.Trim().Length <= PlannerRules.FolderNameMax)
            .WithMessage($"Folder name can be at most {PlannerRules.FolderNameMax} characters.");
        RuleFor(request => request.Kind)
            .Must(kind => Enum.IsDefined(kind))
            .WithMessage("Folder kind is not valid.");
    }
}

public sealed class CaptureRequestValidator : AbstractValidator<CaptureRequest>
{
    public CaptureRequestValidator()
    {
        RuleFor(request => request.Kind)
            .Must(kind => (kind?.Trim().ToLowerInvariant() ?? "") is "task" or "event" or "note")
            .WithMessage("Create a task, event, or page.");
        RuleFor(request => request.Title)
            .Must(title => !string.IsNullOrWhiteSpace(title))
            .WithMessage("Title is required.")
            .Must(title => string.IsNullOrWhiteSpace(title) || title.Trim().Length <= PlannerRules.TitleMax)
            .WithMessage($"Title can be at most {PlannerRules.TitleMax} characters.");
        RuleFor(request => request.Description)
            .Must(description => string.IsNullOrWhiteSpace(description) || description.Trim().Length <= PlannerRules.DescriptionMax)
            .WithMessage($"Description can be at most {PlannerRules.DescriptionMax} characters.");
        RuleFor(request => request.Priority)
            .Must(priority => Enum.IsDefined(priority))
            .WithMessage("Priority must be low, medium, or high.");
        When(request => string.Equals(request.Kind?.Trim(), "event", StringComparison.OrdinalIgnoreCase), () =>
        {
            RuleFor(request => request)
                .Must(request =>
                {
                    var start = request.Start ?? DateTimeOffset.Now;
                    var end = request.End ?? start.AddHours(1);
                    return PlannerRules.EventTimesAreValid(start, end, out _);
                })
                .WithMessage(request =>
                {
                    var start = request.Start ?? DateTimeOffset.Now;
                    var end = request.End ?? start.AddHours(1);
                    PlannerRules.EventTimesAreValid(start, end, out var error);
                    return error ?? "Event times are not valid.";
                });
        });
    }
}

public sealed class TaskQueryValidator : AbstractValidator<TaskQuery>
{
    public TaskQueryValidator()
    {
        RuleFor(query => query.Search).SearchTerm();
        RuleFor(query => query.Page).InclusiveBetween(1, 10_000)
            .WithMessage("Page must be between 1 and 10000.");
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100)
            .WithMessage("Page size must be between 1 and 100.");
        RuleFor(query => query.Status)
            .Must(status => status is null || Enum.IsDefined(status.Value))
            .WithMessage("Status must be todo, in progress, or done.");
        RuleFor(query => query.Priority)
            .Must(priority => priority is null || Enum.IsDefined(priority.Value))
            .WithMessage("Priority must be low, medium, or high.");
    }
}

public sealed class EventRangeQueryValidator : AbstractValidator<EventRangeQuery>
{
    public EventRangeQueryValidator()
    {
        RuleFor(query => query)
            .Must(query => PlannerRules.EventRangeIsValid(query.From, query.To, out _))
            .WithMessage(query =>
            {
                PlannerRules.EventRangeIsValid(query.From, query.To, out var error);
                return error ?? "The event range is not valid.";
            });
        RuleFor(query => query.Search).SearchTerm();
    }
}

public sealed class SearchQueryValidator : AbstractValidator<SearchQuery>
{
    public SearchQueryValidator()
    {
        RuleFor(query => query.Term).SearchTerm();
        RuleFor(query => query.Limit).InclusiveBetween(1, 40)
            .WithMessage("Search can return at most 40 hits.");
    }
}

public sealed class NoteQueryValidator : AbstractValidator<NoteQuery>
{
    public NoteQueryValidator()
    {
        RuleFor(query => query.Search).SearchTerm();
        RuleFor(query => query.Limit).InclusiveBetween(1, 80)
            .WithMessage("Page list can return at most 80 notes.");
        RuleFor(query => query.Page).InclusiveBetween(1, 10_000)
            .WithMessage("Page must be between 1 and 10000.");
        RuleFor(query => query.PageSize).InclusiveBetween(1, 80)
            .WithMessage("Page size must be between 1 and 80.");
    }
}

public sealed class DiagramQueryValidator : AbstractValidator<DiagramQuery>
{
    public DiagramQueryValidator()
    {
        RuleFor(query => query.Search).SearchTerm();
        RuleFor(query => query.Limit).InclusiveBetween(1, 80)
            .WithMessage("Diagram list can return at most 80 diagrams.");
        RuleFor(query => query.Page).InclusiveBetween(1, 10_000)
            .WithMessage("Page must be between 1 and 10000.");
        RuleFor(query => query.PageSize).InclusiveBetween(1, 80)
            .WithMessage("Page size must be between 1 and 80.");
    }
}

public sealed class WorkStatusInputValidator : AbstractValidator<WorkStatusInput>
{
    public WorkStatusInputValidator()
    {
        RuleFor(input => input.Status)
            .Must(status => Enum.IsDefined(status))
            .WithMessage("Status must be todo, in progress, or done.");
    }
}

internal static class SearchTermRules
{
    public static IRuleBuilderOptions<T, string?> SearchTerm<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(term => string.IsNullOrWhiteSpace(term) || (!term.Contains('\0') && term.Trim().Length <= PlannerRules.SearchMax))
            .WithMessage($"Search can be at most {PlannerRules.SearchMax} characters.");
}
