using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NoteValut.Infrastructure.Email;
using NoteValut.Logs;

namespace NoteValut.Admin.Tests;

public class AlertEmailTests : IClassFixture<AdminAppFactory>
{
    private readonly AdminAppFactory _factory;

    public AlertEmailTests(AdminAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Error_log_emails_the_desk_operator()
    {
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IAppLogStore>();
        store.Write(new AppLogEntry(
            0,
            DateTimeOffset.UtcNow,
            "Error",
            "NoteValut.Admin.Tests",
            "Desk overview query failed",
            "System.InvalidOperationException: Desk overview query failed",
            null,
            "/",
            500,
            9));

        var pickup = scope.ServiceProvider.GetRequiredService<IOptions<EmailOptions>>().Value.PickupDirectory;
        string? mail = null;
        for (var i = 0; i < 40 && mail is null; i++)
        {
            if (Directory.Exists(pickup))
            {
                foreach (var path in Directory.GetFiles(pickup, "*.eml"))
                {
                    var text = await File.ReadAllTextAsync(path);
                    if (text.Contains("Desk overview query failed", StringComparison.Ordinal)
                        && text.Contains("desk@localhost", StringComparison.Ordinal))
                    {
                        mail = text;
                        break;
                    }
                }
            }

            if (mail is null)
            {
                await Task.Delay(100);
            }
        }

        Assert.False(string.IsNullOrWhiteSpace(mail));
        Assert.Contains("Note-Valut alert:", mail);
    }
}
