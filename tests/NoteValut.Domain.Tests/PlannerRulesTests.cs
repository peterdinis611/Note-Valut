using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Application.Validation;
using NoteValut.Domain.Enums;

namespace NoteValut.Domain.Tests;

public class PlannerRulesTests
{
    [Fact]
    public void Title_is_required()
    {
        var result = new CreateTaskRequestValidator().Validate(
            new CreateTaskRequest("  ", null, null, TaskPriority.Medium, null, null));
        Assert.Contains("Title is required.", ValidationMessages.From(result));
    }

    [Fact]
    public void Event_end_must_follow_start()
    {
        var start = DateTimeOffset.UtcNow;
        var result = new CreateEventRequestValidator().Validate(
            new CreateEventRequest("Standup", start, start, null, null, null));
        Assert.Contains("Event end must be after start.", ValidationMessages.From(result));
    }

    [Fact]
    public void Capture_rejects_blank_title()
    {
        var result = new CaptureRequestValidator().Validate(
            new CaptureRequest("task", " ", null, null, null, null, TaskPriority.Medium));
        Assert.Contains("Title is required.", ValidationMessages.From(result));
    }

    [Fact]
    public void Register_requires_email_and_password()
    {
        var errors = AuthRules.ValidateRegister("", "", null);
        Assert.Contains("Enter an email and password.", errors);
    }

    [Fact]
    public void Register_rejects_short_password()
    {
        var errors = AuthRules.ValidateRegister("ada@example.com", "short", "Ada");
        Assert.Contains("Password must be at least 8 characters.", errors);
    }

    [Fact]
    public void Folder_name_is_required()
    {
        var result = new CreateFolderRequestValidator().Validate(
            new CreateFolderRequest(" ", null, FolderKind.Notes));
        Assert.Contains("Folder name is required.", ValidationMessages.From(result));
    }

    [Fact]
    public void Tag_name_is_required()
    {
        var result = new CreateTagRequestValidator().Validate(new CreateTagRequest(" # "));
        Assert.Contains("Tag name is required.", ValidationMessages.From(result));
    }

    [Fact]
    public void Search_rejects_long_terms()
    {
        var result = new SearchQueryValidator().Validate(new SearchQuery { Term = new string('a', 121) });
        Assert.Contains("Search can be at most 120 characters.", ValidationMessages.From(result));
    }

    [Fact]
    public void Login_rejects_invalid_email()
    {
        var errors = AuthRules.ValidateLogin("not-an-email", "NoteValut1!");
        Assert.Contains("Enter a valid email.", errors);
    }
}
