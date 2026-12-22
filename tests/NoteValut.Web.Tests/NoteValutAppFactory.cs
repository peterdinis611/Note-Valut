using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace NoteValut.Web.Tests;

public class NoteValutAppFactory : WebApplicationFactory<Program>
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "nv-web-" + Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Directory.CreateDirectory(_root);
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", "Data Source=" + Path.Combine(_root, "app.db"));
        builder.UseSetting("ConnectionStrings:Logs", "Data Source=" + Path.Combine(_root, "logs.db"));
        builder.UseSetting("Jwt:Key", "test-only-note-valut-jwt-signing-key-32ch");
        builder.UseSetting("Email:PickupDirectory", Path.Combine(_root, "mail"));
        builder.UseSetting("Email:PublicBaseUrl", "http://localhost");
        builder.UseSetting("RateLimiting:GlobalPermitLimit", "5000");
        builder.UseSetting("RateLimiting:AuthPermitLimit", "500");
        builder.UseSetting("RateLimiting:UploadPermitLimit", "200");
        builder.UseSetting("RateLimiting:AiPermitLimit", "200");
        builder.UseSetting("RateLimiting:SearchPermitLimit", "500");
        builder.UseSetting("Entra:TenantId", "");
        builder.UseSetting("Entra:ClientId", "");
        builder.UseSetting("Entra:ClientSecret", "");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
        }
    }
}
