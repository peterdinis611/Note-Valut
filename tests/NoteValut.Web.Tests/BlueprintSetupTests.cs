using System.Net;

namespace NoteValut.Web.Tests;

public class BlueprintSetupTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public BlueprintSetupTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Login_page_loads_blueprint_styles_and_theme()
    {
        var client = TestAccounts.Client(_factory);
        var response = await client.GetAsync("/login");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("css/bb-theme.css", html);
        Assert.Contains("_content/BlazorBlueprint.Components/blazorblueprint.css", html);
    }

    [Fact]
    public async Task Blueprint_stylesheet_is_served()
    {
        var client = TestAccounts.Client(_factory);
        var response = await client.GetAsync("/_content/BlazorBlueprint.Components/blazorblueprint.css");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("text/css", response.Content.Headers.ContentType?.MediaType ?? "");
    }
}
