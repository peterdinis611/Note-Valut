using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NoteValut.Infrastructure.Data;
using NoteValut.Web.Auth;

namespace NoteValut.Web.Tests;

public class EntraAuthTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public EntraAuthTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Entra_start_without_configuration_returns_to_login()
    {
        var client = TestAccounts.Client(_factory);
        var response = await client.GetAsync("/account/entra");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/login?error=entra-off", response.Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData("peterdinis611_gmail.com#EXT#@peterdinis611gmail.onmicrosoft.com", "peterdinis611@gmail.com")]
    [InlineData("Hannah.H@Example.com", "hannah.h@example.com")]
    [InlineData("not-an-email", null)]
    public void Guest_upn_becomes_an_email(string input, string? expected)
    {
        Assert.Equal(expected, EntraClaims.NormalizeEmail(input));
    }

    [Fact]
    public async Task Entra_sign_in_creates_and_reuses_a_local_user()
    {
        using var scope = _factory.Services.CreateScope();
        var tokens = scope.ServiceProvider.GetRequiredService<JwtTokenService>();
        var db = scope.ServiceProvider.GetRequiredService<NoteValutDbContext>();

        var first = await tokens.SignInFromEntraAsync("entra-oid-1", "mira.entra@example.com", "Mira");
        Assert.Null(first.Error);
        Assert.NotNull(first.Auth);
        Assert.Equal("mira.entra@example.com", first.Auth.User.Email);
        Assert.Equal("Mira", first.Auth.User.DisplayName);
        Assert.False(first.Auth.User.OnboardingCompleted);
        Assert.False(first.Auth.User.HasPassword);
        Assert.True(await db.Notes.AnyAsync(note => note.UserId == first.Auth.User.Id));

        var second = await tokens.SignInFromEntraAsync("entra-oid-1", "mira.entra@example.com", "Mira");
        Assert.NotNull(second.Auth);
        Assert.Equal(first.Auth.User.Id, second.Auth.User.Id);
    }

    [Fact]
    public async Task Entra_sign_in_refuses_the_demo_mailbox()
    {
        using var scope = _factory.Services.CreateScope();
        var tokens = scope.ServiceProvider.GetRequiredService<JwtTokenService>();
        var result = await tokens.SignInFromEntraAsync("entra-oid-demo", DatabaseSeeder.DemoEmail, "Demo");
        Assert.Null(result.Auth);
        Assert.Equal("entra-demo", result.Error);
    }
}
