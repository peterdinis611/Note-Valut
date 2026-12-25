using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace NoteValut.Admin.Auth;

public static class AdminRateLimiting
{
    public const string Auth = "admin-auth";

    public static IServiceCollection AddAdminRateLimiting(this IServiceCollection services, IConfiguration config)
    {
        var globalLimit = config.GetValue("RateLimiting:GlobalPermitLimit", 240);
        var authLimit = config.GetValue("RateLimiting:AuthPermitLimit", 8);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, token) =>
            {
                var http = context.HttpContext;
                http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                http.Response.Headers.RetryAfter = "60";
                if (http.Request.Path.StartsWithSegments("/account"))
                {
                    http.Response.Redirect("/login?error=rate");
                    return;
                }

                await http.Response.WriteAsync("Too many requests. Wait a moment and try again.", token);
            };

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
                RateLimitPartition.GetFixedWindowLimiter(ClientKey(http), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = globalLimit,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));

            options.AddPolicy(Auth, http =>
                RateLimitPartition.GetFixedWindowLimiter("auth:" + ClientKey(http), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = authLimit,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));
        });

        return services;
    }

    public static string ClientKey(HttpContext http) =>
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
