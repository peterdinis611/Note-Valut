using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NoteValut.Infrastructure.Email;
using NoteValut.Logs;

namespace NoteValut.Web.Tests;

public class AlertEmailTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public AlertEmailTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Error_log_emails_the_vault_admin()
    {
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IAppLogStore>();
        store.Write(new AppLogEntry(
            0,
            DateTimeOffset.UtcNow,
            "Error",
            "NoteValut.Tests",
            "Vault disk check failed",
            "System.InvalidOperationException: Vault disk check failed",
            null,
            "/health",
            500,
            12));

        var mail = await WaitForMailAsync("Vault disk check failed");
        Assert.Contains("hannah.h@example.com", mail);
        Assert.Contains("Note-Valut alert:", mail);
        Assert.Contains("Vault disk check failed", mail);
    }

    [Fact]
    public async Task Warning_log_does_not_email_the_admin()
    {
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IAppLogStore>();
        var pickup = Pickup();
        var before = Directory.Exists(pickup) ? Directory.GetFiles(pickup, "*.eml").Length : 0;

        store.Write(new AppLogEntry(
            0,
            DateTimeOffset.UtcNow,
            "Warning",
            "NoteValut.Tests",
            "Slow request warning only",
            null,
            null,
            "/notes",
            200,
            800));

        await Task.Delay(600);
        var after = Directory.Exists(pickup) ? Directory.GetFiles(pickup, "*.eml") : [];
        Assert.DoesNotContain(after, path => File.ReadAllText(path).Contains("Slow request warning only"));
        Assert.True(after.Length <= before + 1);
    }

    private string Pickup()
    {
        using var scope = _factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IOptions<EmailOptions>>().Value.PickupDirectory;
    }

    private async Task<string> WaitForMailAsync(string marker)
    {
        var pickup = Pickup();
        for (var i = 0; i < 40; i++)
        {
            if (Directory.Exists(pickup))
            {
                foreach (var path in Directory.GetFiles(pickup, "*.eml"))
                {
                    var text = await File.ReadAllTextAsync(path);
                    if (text.Contains(marker, StringComparison.Ordinal))
                    {
                        return text;
                    }
                }
            }

            await Task.Delay(100);
        }

        throw new InvalidOperationException("Alert email did not arrive in the pickup directory.");
    }
}
