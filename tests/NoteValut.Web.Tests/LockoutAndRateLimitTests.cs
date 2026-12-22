using System.Net;
using System.Net.Http.Json;
using NoteValut.Web.Auth;

namespace NoteValut.Web.Tests;

public class LockoutTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public LockoutTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Account_locks_after_five_failed_passwords()
    {
        var (_, email, _) = await TestAccounts.RegisterConfirmedAsync(_factory);
        var client = TestAccounts.Client(_factory);

        HttpResponseMessage? last = null;
        for (var i = 0; i < 5; i++)
        {
            last = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "WrongPass1!"));
        }

        Assert.Equal(HttpStatusCode.Locked, last?.StatusCode);

        var locked = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, TestAccounts.Password));
        Assert.Equal(HttpStatusCode.Locked, locked.StatusCode);
    }
}

public sealed class RateLimitedAppFactory : NoteValutAppFactory
{
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("RateLimiting:AuthPermitLimit", "12");
    }
}

public class RateLimitTests : IClassFixture<RateLimitedAppFactory>
{
    private readonly RateLimitedAppFactory _factory;

    public RateLimitTests(RateLimitedAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Auth_endpoints_stop_after_twelve_requests_a_minute()
    {
        var client = TestAccounts.Client(_factory);
        HttpResponseMessage? last = null;
        for (var i = 0; i < 13; i++)
        {
            last = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("nobody@example.com", "WrongPass1!"));
        }

        Assert.NotNull(last);
        Assert.Equal(HttpStatusCode.TooManyRequests, last.StatusCode);
        Assert.Equal("60", last.Headers.RetryAfter?.Delta?.TotalSeconds.ToString("0") ?? last.Headers.GetValues("Retry-After").Single());
    }
}
