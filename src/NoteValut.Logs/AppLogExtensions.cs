using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace NoteValut.Logs;

public static class AppLogExtensions
{
    public static IServiceCollection AddAppLogs(this IServiceCollection services, string connectionString)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton(_ => new SqliteAppLogStore(connectionString));
        services.AddSingleton<IAppLogStore>(sp =>
            new AlertingAppLogStore(
                sp.GetRequiredService<SqliteAppLogStore>(),
                sp.GetService<IAppAlertSink>()));
        services.AddSingleton<ILoggerProvider, AppLogProvider>();
        return services;
    }

    public static IApplicationBuilder UseAppLogs(this IApplicationBuilder app) =>
        app.UseMiddleware<AppLogMiddleware>();
}
