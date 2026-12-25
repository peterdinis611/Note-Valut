using Microsoft.EntityFrameworkCore;

namespace NoteValut.Admin.Auth;

public static class AdminIdentitySeeder
{
    public const string DevelopmentEmail = "desk@localhost";
    public const string DevelopmentPassword = "NoteValutAdmin1!";

    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AdminDbContext>();
        await db.Database.EnsureCreatedAsync();

        if (await db.Operators.AnyAsync())
        {
            return;
        }

        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var env = scope.ServiceProvider.GetRequiredService<IHostEnvironment>();
        var email = config["AdminAuth:SeedEmail"];
        var password = config["AdminAuth:SeedPassword"];
        var name = config["AdminAuth:SeedName"] ?? "Desk";

        if (env.IsDevelopment())
        {
            email = string.IsNullOrWhiteSpace(email) ? DevelopmentEmail : email;
            password = string.IsNullOrWhiteSpace(password) ? DevelopmentPassword : password;
        }

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException("AdminAuth:SeedEmail and AdminAuth:SeedPassword must create the first admin operator.");
        }

        var directory = scope.ServiceProvider.GetRequiredService<AdminDirectory>();
        await directory.CreateAsync(email, name, password, AdminRoles.SuperAdmin);
    }
}
