using System.Net;
using System.Net.Http.Json;
using NoteValut.Application.Dtos;
using NoteValut.Application.Validation;

namespace NoteValut.Web.Tests;

public class TemplateApiTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public TemplateApiTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task List_includes_built_in_templates()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var templates = await client.GetFromJsonAsync<IReadOnlyList<TemplateListItemDto>>("/api/templates?lang=en");
        Assert.NotNull(templates);
        Assert.Contains(templates, item => item.BuiltIn && item.Key == "meeting");
        Assert.Contains(templates, item => item.Title == "Meeting notes");
    }

    [Fact]
    public async Task User_can_create_edit_apply_and_delete_a_template()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var createdResponse = await client.PostAsJsonAsync("/api/templates", new CreateTemplateRequest(
            "Sprint notes",
            "Stand-up stencil",
            "work",
            "<h2>Sprint</h2><p>What moved?</p>"));
        Assert.Equal(HttpStatusCode.OK, createdResponse.StatusCode);
        var created = await createdResponse.Content.ReadFromJsonAsync<TemplateDto>();
        Assert.NotNull(created);
        Assert.Equal("Sprint notes", created.Title);
        Assert.False(created.BuiltIn);

        var savedResponse = await client.PutAsJsonAsync($"/api/templates/{created.Id}", new SaveTemplateRequest(
            "Sprint recap",
            "Updated stencil",
            "work",
            "<h2>Recap</h2><p>Shipped the list.</p>"));
        Assert.Equal(HttpStatusCode.OK, savedResponse.StatusCode);

        var appliedResponse = await client.PostAsync($"/api/templates/{created.Id}/apply", null);
        Assert.Equal(HttpStatusCode.OK, appliedResponse.StatusCode);
        var note = await appliedResponse.Content.ReadFromJsonAsync<NoteDto>();
        Assert.Equal("Sprint recap", note?.Title);
        Assert.Contains("Shipped the list.", note?.Content);

        var deleted = await client.DeleteAsync($"/api/templates/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        var missing = await client.GetAsync($"/api/templates/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Built_in_template_can_be_copied_and_applied()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var preset = TemplateCatalog.Find("weekly", "en");
        Assert.NotNull(preset);

        var applied = await client.PostAsync($"/api/templates/{preset.Id}/apply?lang=en", null);
        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
        var note = await applied.Content.ReadFromJsonAsync<NoteDto>();
        Assert.Equal("Weekly review", note?.Title);
        Assert.Contains("Focus for next week", note?.Content);

        var copiedResponse = await client.PostAsJsonAsync("/api/templates", new CreateTemplateRequest(
            "",
            FromPreset: "weekly",
            Language: "en"));
        Assert.Equal(HttpStatusCode.OK, copiedResponse.StatusCode);
        var copied = await copiedResponse.Content.ReadFromJsonAsync<TemplateDto>();
        Assert.Equal("Weekly review", copied?.Title);
        Assert.False(copied?.BuiltIn);
    }

    [Fact]
    public async Task Built_in_templates_cannot_be_edited_or_deleted()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var preset = TemplateCatalog.Find("daily", "en");
        Assert.NotNull(preset);

        var saved = await client.PutAsJsonAsync($"/api/templates/{preset.Id}", new SaveTemplateRequest(
            "Changed", null, "personal", "<p>Nope</p>"));
        Assert.Equal(HttpStatusCode.BadRequest, saved.StatusCode);

        var deleted = await client.DeleteAsync($"/api/templates/{preset.Id}");
        Assert.Equal(HttpStatusCode.BadRequest, deleted.StatusCode);
    }

    [Fact]
    public async Task Users_cannot_see_each_others_templates()
    {
        var (alice, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var (bob, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);

        var createdResponse = await alice.PostAsJsonAsync("/api/templates", new CreateTemplateRequest("Alice only"));
        createdResponse.EnsureSuccessStatusCode();
        var created = await createdResponse.Content.ReadFromJsonAsync<TemplateDto>();
        Assert.NotNull(created);

        var bobGet = await bob.GetAsync($"/api/templates/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, bobGet.StatusCode);

        var bobList = await bob.GetFromJsonAsync<IReadOnlyList<TemplateListItemDto>>("/api/templates");
        Assert.DoesNotContain(bobList ?? [], item => item.Title == "Alice only");
    }

    [Fact]
    public async Task Search_finds_built_in_templates_in_the_requested_language()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var english = await client.GetFromJsonAsync<IReadOnlyList<SearchHitDto>>("/api/search?q=Meeting&limit=12");
        Assert.Contains(english ?? [], hit => hit.Kind == "template" && hit.Title == "Meeting notes");

        var slovak = await client.GetFromJsonAsync<IReadOnlyList<SearchHitDto>>("/api/search?q=Denn%C3%ADk&limit=12&lang=sk");
        Assert.Contains(slovak ?? [], hit => hit.Kind == "template" && hit.Title == "Denník");
    }

    [Fact]
    public async Task Unknown_preset_is_rejected()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var created = await client.PostAsJsonAsync("/api/templates", new CreateTemplateRequest(
            "Copy",
            FromPreset: "not-a-real-preset"));
        Assert.Equal(HttpStatusCode.BadRequest, created.StatusCode);
    }
}
