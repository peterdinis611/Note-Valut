using NoteValut.Application.Dtos;
using NoteValut.Application.Validation;
using NoteValut.Domain.Enums;

namespace NoteValut.Domain.Tests;

public class PlannerRulesTests
{
    [Fact]
    public void Title_is_required()
    {
        var errors = new List<string>();
        PlannerRules.RequireTitle("  ", "Title", errors);
        Assert.Contains("Title is required.", errors);
    }

    [Fact]
    public void Event_end_must_follow_start()
    {
        var errors = new List<string>();
        var start = DateTimeOffset.UtcNow;
        PlannerRules.ValidateEventTimes(start, start, errors);
        Assert.Contains("Event end must be after start.", errors);
    }

    [Fact]
    public void Capture_rejects_blank_title()
    {
        var errors = new List<string>();
        PlannerRules.ValidateCapture(new CaptureRequest("task", " ", null, null, null, null, TaskPriority.Medium), errors);
        Assert.Contains("Title is required.", errors);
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
        var errors = new List<string>();
        PlannerRules.RequireFolderName(" ", errors);
        Assert.Contains("Folder name is required.", errors);
    }

    [Fact]
    public void Search_rejects_long_terms()
    {
        var errors = new List<string>();
        PlannerRules.NormalizeSearch(new string('a', 121), errors);
        Assert.Contains("Search can be at most 120 characters.", errors);
    }

    [Fact]
    public void Login_rejects_invalid_email()
    {
        var errors = AuthRules.ValidateLogin("not-an-email", "NoteValut1!");
        Assert.Contains("Enter a valid email.", errors);
    }
}
