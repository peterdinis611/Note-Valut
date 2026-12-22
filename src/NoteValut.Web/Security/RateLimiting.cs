using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace NoteValut.Web.Security;

public static class RateLimiting
{
    public const string Auth = "auth";
    public const string Upload = "upload";
    public const string Ai = "ai";
    public const string Search = "search";

    public static IServiceCollection AddNoteValutRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = OnRejectedAsync;

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
                RateLimitPartition.GetFixedWindowLimiter(ClientKey(http), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 420,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));

            options.AddPolicy(Auth, http =>
                RateLimitPartition.GetFixedWindowLimiter("auth:" + ClientKey(http), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 12,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));

            options.AddPolicy(Upload, http =>
                RateLimitPartition.GetFixedWindowLimiter("upload:" + UserOrIp(http), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 20,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));

            options.AddPolicy(Ai, http =>
                RateLimitPartition.GetFixedWindowLimiter("ai:" + UserOrIp(http), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 30,
                    Window = TimeSpan.FromMinutes(5),
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));

            options.AddPolicy(Search, http =>
                RateLimitPartition.GetFixedWindowLimiter("search:" + UserOrIp(http), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 60,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));
        });

        return services;
    }

    public static string ClientKey(HttpContext http) =>
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static string UserOrIp(HttpContext http)
    {
        var userId = http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        return string.IsNullOrWhiteSpace(userId) ? ClientKey(http) : userId;
    }

    private static async ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken token)
    {
        var http = context.HttpContext;
        http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        http.Response.Headers.RetryAfter = "60";

        if (http.Request.Path.StartsWithSegments("/api"))
        {
            await http.Response.WriteAsJsonAsync(new { error = "Too many requests. Wait a moment and try again." }, token);
            return;
        }

        if (http.Request.Path.StartsWithSegments("/account"))
        {
            http.Response.Redirect("/login?error=rate");
            return;
        }

        await http.Response.WriteAsync("Too many requests. Wait a moment and try again.", token);
    }
}
