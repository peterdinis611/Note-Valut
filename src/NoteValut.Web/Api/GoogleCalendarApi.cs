using NoteValut.Application.Abstractions;
using NoteValut.Application.Dtos;

namespace NoteValut.Web.Api;

public static class GoogleCalendarApi
{
    public static IEndpointRouteBuilder MapGoogleCalendarApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/calendar/google").RequireAuthorization();

        api.MapGet("/", async (HttpContext http, ICurrentUser user, IGoogleCalendarService google) =>
            Results.Ok(await google.GetStatusAsync(user.UserId, RedirectUri(http))));

        api.MapPut("/", async (HttpContext http, ICurrentUser user, IGoogleCalendarService google, SaveGoogleCalendarRequest request) =>
            Results.Ok(await google.SaveCredentialsAsync(user.UserId, RedirectUri(http), request)));

        api.MapPost("/start", async (HttpContext http, ICurrentUser user, IGoogleCalendarService google) =>
            Results.Ok(new { url = await google.CreateAuthorizationUrlAsync(user.UserId, RedirectUri(http)) }));

        api.MapPut("/calendars", async (HttpContext http, ICurrentUser user, IGoogleCalendarService google, SaveGoogleCalendarsRequest request) =>
            Results.Ok(await google.SaveCalendarsAsync(user.UserId, RedirectUri(http), request)));

        api.MapPost("/sync", async (HttpContext http, ICurrentUser user, IGoogleCalendarService google) =>
            Results.Ok(await google.SyncAsync(user.UserId, RedirectUri(http))));

        api.MapDelete("/", async (ICurrentUser user, IGoogleCalendarService google) =>
        {
            await google.DisconnectAsync(user.UserId);
            return Results.NoContent();
        });

        app.MapGet("/calendar/google/callback", async (
            HttpContext http,
            ICurrentUser user,
            IGoogleCalendarService google,
            string? code,
            string? state,
            string? error) =>
        {
            if (!user.IsAuthenticated)
            {
                return Results.Redirect("/login");
            }

            if (!string.IsNullOrWhiteSpace(error) || string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state))
            {
                return Results.Redirect("/calendar?google=denied");
            }

            try
            {
                await google.CompleteAuthorizationAsync(user.UserId, code, state, RedirectUri(http));
                return Results.Redirect("/calendar?google=connected");
            }
            catch (Exception)
            {
                return Results.Redirect("/calendar?google=failed");
            }
        }).RequireAuthorization();

        return app;
    }

    public static string RedirectUri(HttpContext http)
    {
        var configured = http.RequestServices.GetRequiredService<IConfiguration>()["Email:PublicBaseUrl"];
        var origin = string.IsNullOrWhiteSpace(configured)
            ? $"{http.Request.Scheme}://{http.Request.Host.Value}"
            : configured.TrimEnd('/');
        return origin + "/calendar/google/callback";
    }
}
