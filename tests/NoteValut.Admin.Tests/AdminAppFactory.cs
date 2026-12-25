using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace NoteValut.Admin.Tests;

public sealed class AdminAppFactory : WebApplicationFactory<Program>
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "nv-admin-" + Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Directory.CreateDirectory(_root);
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", "Data Source=" + Path.Combine(_root, "app.db"));
        builder.UseSetting("ConnectionStrings:Logs", "Data Source=" + Path.Combine(_root, "logs.db"));
        builder.UseSetting("ConnectionStrings:Admin", "Data Source=" + Path.Combine(_root, "admin.db"));
        builder.UseSetting("AdminJwt:Key", "test-only-note-valut-admin-jwt-signing-key");
        builder.UseSetting("AdminAuth:SeedEmail", "desk@localhost");
        builder.UseSetting("AdminAuth:SeedPassword", "NoteValutAdmin1!");
        builder.UseSetting("Email:PickupDirectory", Path.Combine(_root, "mail"));
        builder.UseSetting("Email:PublicBaseUrl", "http://localhost:5269");
        builder.UseSetting("Vault:PublicBaseUrl", "http://localhost:5269");
        builder.UseSetting("Storage:FilesRoot", Path.Combine(_root, "files"));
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
