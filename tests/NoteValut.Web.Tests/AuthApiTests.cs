using System.Net;
using System.Net.Http.Json;
using NoteValut.Infrastructure.Data;
using NoteValut.Web.Auth;

namespace NoteValut.Web.Tests;

public class AuthApiTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public AuthApiTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Demo_login_returns_the_demo_user()
    {
        var client = TestAccounts.Client(_factory);
        var response = await client.PostAsync("/api/auth/demo", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth);
        Assert.Equal(DatabaseSeeder.DemoEmail, auth.User.Email);
        Assert.True(auth.User.OnboardingCompleted);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith("nv-access=", StringComparison.Ordinal));
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), cookie => cookie.Contains("httponly", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Wrong_password_is_rejected()
    {
        var client = TestAccounts.Client(_factory);
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(DatabaseSeeder.DemoEmail, "WrongPass1!"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Register_requires_email_confirmation_before_login()
    {
        var client = TestAccounts.Client(_factory);
        var email = $"pending-{Guid.NewGuid():N}@example.com";
        var registered = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, TestAccounts.Password, "Pending"));
        Assert.Equal(HttpStatusCode.Accepted, registered.StatusCode);

        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, TestAccounts.Password));
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
    }

    [Fact]
    public async Task Confirmed_user_can_sign_in_and_read_profile()
    {
        var (client, email, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var me = await client.GetFromJsonAsync<AuthUserDto>("/api/auth/me");
        Assert.NotNull(me);
        Assert.Equal(email, me.Email);
        Assert.True(me.OnboardingCompleted);
    }

    [Fact]
    public async Task Incomplete_user_can_finish_onboarding()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory, completeOnboarding: false);
        var before = await client.GetFromJsonAsync<AuthUserDto>("/api/auth/me");
        Assert.False(before?.OnboardingCompleted);

        var saved = await client.PostAsJsonAsync("/api/auth/onboarding", new OnboardingRequest(
            "Vera Novak", "sk", "dark", "Europe/Bratislava", 1, "09:00", "17:00", "mixed"));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        var after = await client.GetFromJsonAsync<AuthUserDto>("/api/auth/me");
        Assert.True(after?.OnboardingCompleted);
        Assert.Equal("Vera Novak", after?.DisplayName);
    }

    [Fact]
    public async Task Onboarding_rejects_an_invalid_workday()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory, completeOnboarding: false);
        var saved = await client.PostAsJsonAsync("/api/auth/onboarding", new OnboardingRequest(
            "Vera", "sk", "dark", "Europe/Bratislava", 1, "18:00", "09:00", "mixed"));
        Assert.Equal(HttpStatusCode.BadRequest, saved.StatusCode);
    }

    [Fact]
    public async Task Profile_save_round_trips_the_account_details()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var saved = await client.PostAsJsonAsync("/api/auth/profile", new ProfileUpdateRequest(
            "Ada Lovelace", "Archivist", "Keeps the shelves.", "Košice", "12h"));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        var me = await client.GetFromJsonAsync<AuthUserDto>("/api/auth/me");
        Assert.NotNull(me);
        Assert.Equal("Ada Lovelace", me.DisplayName);
        Assert.Equal("Archivist", me.JobTitle);
        Assert.Equal("Keeps the shelves.", me.Bio);
        Assert.Equal("Košice", me.City);
        Assert.Equal("12h", me.ClockFormat);
    }

    [Fact]
    public async Task Profile_save_rejects_an_overlong_city()
    {
        var (client, _, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var saved = await client.PostAsJsonAsync("/api/auth/profile", new ProfileUpdateRequest(
            "Ada", "Archivist", "Notes", new string('C', 81), "24h"));
        Assert.Equal(HttpStatusCode.BadRequest, saved.StatusCode);
    }

    [Fact]
    public async Task Logout_clears_the_session()
    {
        var client = await TestAccounts.DemoAsync(_factory);
        var logout = await client.PostAsJsonAsync("/api/auth/logout", new RefreshRequest(null));
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task Refresh_rotates_the_session()
    {
        var client = await TestAccounts.DemoAsync(_factory);
        var refreshed = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(null));
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);

        var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Demo_account_does_not_lock_after_failed_attempts()
    {
        var client = TestAccounts.Client(_factory);
        for (var i = 0; i < 6; i++)
        {
            var failed = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(DatabaseSeeder.DemoEmail, "WrongPass1!"));
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        var demo = await client.PostAsync("/api/auth/demo", null);
        Assert.Equal(HttpStatusCode.OK, demo.StatusCode);
    }
}
