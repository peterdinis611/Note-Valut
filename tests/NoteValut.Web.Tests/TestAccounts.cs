using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Identity;
using NoteValut.Web.Auth;

namespace NoteValut.Web.Tests;

internal static class TestAccounts
{
    public const string Password = "NoteValut1!";

    public static HttpClient Client(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

    public static async Task<HttpClient> DemoAsync(WebApplicationFactory<Program> factory)
    {
        var client = Client(factory);
        var response = await client.PostAsync("/api/auth/demo", null);
        response.EnsureSuccessStatusCode();
        return client;
    }

    public static async Task<(HttpClient Client, string Email, string UserId)> RegisterConfirmedAsync(
        WebApplicationFactory<Program> factory,
        bool completeOnboarding = true)
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";
        var client = Client(factory);
        var registered = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, Password, "Tester"));
        Assert.Equal(System.Net.HttpStatusCode.Accepted, registered.StatusCode);

        string userId;
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByEmailAsync(email);
            Assert.NotNull(user);
            userId = user.Id;
            var token = await users.GenerateEmailConfirmationTokenAsync(user);
            var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            var confirmed = await client.GetAsync($"/api/auth/confirm-email?userId={Uri.EscapeDataString(user.Id)}&token={Uri.EscapeDataString(encoded)}");
            confirmed.EnsureSuccessStatusCode();
        }

        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));
        login.EnsureSuccessStatusCode();

        if (completeOnboarding)
        {
            var onboarded = await client.PostAsJsonAsync("/api/auth/onboarding", new OnboardingRequest(
                "Tester", "en", "dark", "UTC", 1, "09:00", "17:00", "work"));
            onboarded.EnsureSuccessStatusCode();
        }

        return (client, email, userId);
    }

    public static async Task<Guid> FirstNoteIdAsync(WebApplicationFactory<Program> factory, string userId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoteValutDbContext>();
        var note = db.Notes.Where(item => item.UserId == userId).Select(item => item.Id).FirstOrDefault();
        if (note != Guid.Empty)
        {
            return note;
        }

        var notes = scope.ServiceProvider.GetRequiredService<NoteValut.Application.Abstractions.INoteService>();
        var created = await notes.CreateAsync(userId, new NoteValut.Application.Dtos.CreateNoteRequest("Test page", null));
        return created.Id;
    }

    public static void Json(HttpClient client) =>
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
}
