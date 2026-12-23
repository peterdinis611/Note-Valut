using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Application.Validation;
using NoteValut.Domain.Enums;

namespace NoteValut.Domain.Tests;

public class PlannerRulesMoreTests
{
    [Fact]
    public void Blank_note_title_becomes_untitled()
    {
        Assert.Equal("Untitled", PlannerRules.NoteTitle("  "));
        Assert.Equal("Inbox", PlannerRules.NoteTitle(" Inbox "));
    }

    [Fact]
    public void Tags_are_trimmed_and_deduplicated()
    {
        var tags = PlannerRules.NormalizeTags([" Work ", "work", "", "Home"]);
        Assert.Equal(["Work", "Home"], tags);
    }

    [Fact]
    public void Too_many_tags_are_rejected()
    {
        var tags = Enumerable.Range(1, PlannerRules.TagCountMax + 1).Select(i => $"tag{i}").ToArray();
        Assert.False(PlannerRules.TagsAreValid(tags, out var error));
        Assert.Equal($"You can add at most {PlannerRules.TagCountMax} tags.", error);
    }

    [Fact]
    public void Search_strips_null_bytes_and_clips()
    {
        Assert.Null(PlannerRules.NormalizeSearch("   "));
        Assert.Equal("vault", PlannerRules.NormalizeSearch("va\0ult"));
        Assert.Equal(new string('a', PlannerRules.SearchMax), PlannerRules.NormalizeSearch(new string('a', PlannerRules.SearchMax + 8)));
    }

    [Fact]
    public void Task_title_cannot_exceed_limit()
    {
        var result = new CreateTaskRequestValidator().Validate(
            new CreateTaskRequest(new string('T', PlannerRules.TitleMax + 1), null, null, TaskPriority.Medium, null, null));
        Assert.Contains($"Title can be at most {PlannerRules.TitleMax} characters.", ValidationMessages.From(result));
    }

    [Fact]
    public void Event_range_cannot_run_backwards()
    {
        var start = DateTimeOffset.UtcNow;
        var result = new EventRangeQueryValidator().Validate(new EventRangeQuery
        {
            From = start,
            To = start.AddDays(-1)
        });
        Assert.False(result.IsValid);
    }

    [Fact]
    public void Capture_rejects_unknown_kind()
    {
        var result = new CaptureRequestValidator().Validate(
            new CaptureRequest("habit", "Walk", null, null, null, null, TaskPriority.Medium));
        Assert.Contains("Create a task, event, or page.", ValidationMessages.From(result));
    }

    [Fact]
    public void Note_query_rejects_zero_page()
    {
        var result = new NoteQueryValidator().Validate(new NoteQuery { Page = 0, PageSize = 20 });
        Assert.False(result.IsValid);
    }

    [Fact]
    public void Search_rejects_null_bytes()
    {
        var result = new SearchQueryValidator().Validate(new SearchQuery { Term = "va\0ult" });
        Assert.Contains($"Search can be at most {PlannerRules.SearchMax} characters.", ValidationMessages.From(result));
    }

    [Fact]
    public void Update_task_rejects_blank_title()
    {
        var result = new UpdateTaskRequestValidator().Validate(
            new UpdateTaskRequest("  ", null, null, TaskPriority.Medium, null));
        Assert.Contains("Title is required.", ValidationMessages.From(result));
    }

    [Fact]
    public void Task_query_rejects_zero_page()
    {
        var result = new TaskQueryValidator().Validate(new TaskQuery { Page = 0, PageSize = 20 });
        Assert.Contains("Page must be between 1 and 10000.", ValidationMessages.From(result));
    }
}
