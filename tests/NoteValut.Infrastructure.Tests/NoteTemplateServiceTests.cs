using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Application.Validation;

namespace NoteValut.Infrastructure.Tests;

public class NoteTemplateServiceTests : IAsyncLifetime
{
    private readonly InfraHost _host = new();

    public Task InitializeAsync() => _host.InitializeAsync();

    public Task DisposeAsync() => _host.DisposeAsync().AsTask();

    [Fact]
    public async Task Templates_are_isolated_between_users()
    {
        using var scope = _host.Services.CreateScope();
        var templates = scope.ServiceProvider.GetRequiredService<INoteTemplateService>();

        var created = await templates.CreateAsync("user-a", new CreateTemplateRequest("Private stencil"));
        Assert.Null(await templates.GetAsync("user-b", created.Id));
        Assert.NotNull(await templates.GetAsync("user-a", created.Id));
    }

    [Fact]
    public async Task Saving_a_template_strips_scripts()
    {
        using var scope = _host.Services.CreateScope();
        var templates = scope.ServiceProvider.GetRequiredService<INoteTemplateService>();
        var created = await templates.CreateAsync("user-a", new CreateTemplateRequest("Safe"));

        var saved = await templates.SaveAsync("user-a", created.Id, new SaveTemplateRequest(
            "Safe",
            "Keep the useful bits",
            "study",
            """<p>Keep</p><script>alert(1)</script>"""));

        Assert.NotNull(saved);
        Assert.Contains("Keep", saved.Content);
        Assert.DoesNotContain("script", saved.Content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Applying_a_preset_creates_a_page()
    {
        using var scope = _host.Services.CreateScope();
        var templates = scope.ServiceProvider.GetRequiredService<INoteTemplateService>();
        var notes = scope.ServiceProvider.GetRequiredService<INoteService>();
        var preset = TemplateCatalog.Find("meeting", "sk");
        Assert.NotNull(preset);

        var note = await templates.ApplyAsync("user-a", preset.Id, "sk");
        Assert.Equal("Zápis zo stretnutia", note.Title);
        Assert.Contains("Ďalšie kroky", note.Content);
        Assert.NotNull(await notes.GetAsync("user-a", note.Id));
    }

    [Fact]
    public async Task Templates_are_paged()
    {
        using var scope = _host.Services.CreateScope();
        var templates = scope.ServiceProvider.GetRequiredService<INoteTemplateService>();
        var page = await templates.ListPagedAsync("user-a", new TemplateQuery { Language = "en", Page = 1, PageSize = 4 });
        Assert.Equal(4, page.Items.Count);
        Assert.True(page.TotalCount >= 10);
        Assert.True(page.TotalPages >= 3);
        var second = await templates.ListPagedAsync("user-a", new TemplateQuery { Language = "en", Page = 2, PageSize = 4 });
        Assert.Equal(2, second.Page);
        Assert.DoesNotContain(second.Items, item => page.Items.Any(first => first.Id == item.Id));
    }

    [Fact]
    public async Task Blank_copy_of_unknown_preset_is_rejected()
    {
        using var scope = _host.Services.CreateScope();
        var templates = scope.ServiceProvider.GetRequiredService<INoteTemplateService>();
        var error = await Assert.ThrowsAsync<ValidationException>(() =>
            templates.CreateAsync("user-a", new CreateTemplateRequest("Nope", FromPreset: "missing")));
        Assert.Contains("That built-in template is gone.", error.Errors);
    }
}
