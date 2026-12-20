using Microsoft.AspNetCore.Mvc;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Validation;
using NoteValut.Infrastructure.Data;

namespace NoteValut.Web.Auth;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/account/login", async (
            HttpContext http,
            JwtTokenService tokens,
            [FromForm] string email,
            [FromForm] string password) =>
        {
            var loginErrors = AuthRules.ValidateLogin(email, password);
            if (loginErrors.Count > 0)
            {
                var code = loginErrors.Any(error => error.Contains("valid email", StringComparison.OrdinalIgnoreCase))
                    ? "email"
                    : "missing";
                return Results.Redirect($"/login?error={code}");
            }

            var auth = await tokens.LoginAsync(email.Trim(), password);
            if (auth is null)
            {
                return Results.Redirect("/login?error=1");
            }

            tokens.WriteCookies(http, auth);
            return Results.Redirect("/dashboard");
        });

        app.MapPost("/account/demo", async (HttpContext http, JwtTokenService tokens) =>
        {
            var auth = await tokens.LoginAsync(DatabaseSeeder.DemoEmail, DatabaseSeeder.DemoPassword);
            if (auth is null)
            {
                return Results.Redirect("/login?error=1");
            }

            tokens.WriteCookies(http, auth);
            return Results.Redirect("/dashboard");
        });

        app.MapPost("/account/register", async (
            HttpContext http,
            JwtTokenService tokens,
            [FromForm] string email,
            [FromForm] string password,
            [FromForm] string? displayName) =>
        {
            var (auth, errors) = await tokens.RegisterAsync(email, password, displayName);
            if (auth is null)
            {
                return Results.Redirect($"/register?error={AuthRules.RegisterErrorCode(errors)}");
            }

            tokens.WriteCookies(http, auth);
            return Results.Redirect("/dashboard");
        });

        app.MapPost("/account/logout", async (HttpContext http, JwtTokenService tokens) =>
        {
            http.Request.Cookies.TryGetValue(AuthCookies.Refresh, out var refresh);
            await tokens.RevokeAsync(refresh);
            tokens.ClearCookies(http);
            return Results.Redirect("/");
        });

        app.MapPost("/account/profile", async (
            HttpContext http,
            JwtTokenService tokens,
            ICurrentUser current,
            [FromForm] string? displayName) =>
        {
            if (!current.IsAuthenticated || string.IsNullOrWhiteSpace(current.UserId))
            {
                return Results.Redirect("/login");
            }

            var errors = await tokens.UpdateDisplayNameAsync(current.UserId, displayName);
            if (errors.Count > 0)
            {
                return Results.Redirect("/settings?area=account&error=name");
            }

            http.Request.Cookies.TryGetValue(AuthCookies.Refresh, out var refresh);
            var auth = await tokens.ReissueAsync(current.UserId, refresh);
            if (auth is null)
            {
                tokens.ClearCookies(http);
                return Results.Redirect("/login");
            }

            tokens.WriteCookies(http, auth);
            return Results.Redirect("/settings?area=account&saved=name");
        }).RequireAuthorization();

        app.MapPost("/account/password", async (
            HttpContext http,
            JwtTokenService tokens,
            ICurrentUser current,
            [FromForm] string? currentPassword,
            [FromForm] string? newPassword,
            [FromForm] string? confirmPassword) =>
        {
            if (!current.IsAuthenticated || string.IsNullOrWhiteSpace(current.UserId))
            {
                return Results.Redirect("/login");
            }

            var errors = await tokens.ChangePasswordAsync(current.UserId, currentPassword, newPassword, confirmPassword);
            if (errors.Count > 0)
            {
                var code = errors.Any(error => error.Contains("demo", StringComparison.OrdinalIgnoreCase)) ? "demo"
                    : errors.Any(error => error.Contains("did not match", StringComparison.OrdinalIgnoreCase)) ? "current"
                    : errors.Any(error => error.Contains("do not match", StringComparison.OrdinalIgnoreCase)) ? "mismatch"
                    : "password";
                return Results.Redirect($"/settings?area=account&error={code}");
            }

            http.Request.Cookies.TryGetValue(AuthCookies.Refresh, out var refresh);
            var auth = await tokens.ReissueAsync(current.UserId, refresh);
            if (auth is null)
            {
                tokens.ClearCookies(http);
                return Results.Redirect("/login");
            }

            tokens.WriteCookies(http, auth);
            return Results.Redirect("/settings?area=account&saved=password");
        }).RequireAuthorization();

        var api = app.MapGroup("/api/auth");

        api.MapPost("/login", async (HttpContext http, JwtTokenService tokens, LoginRequest request) =>
        {
            var loginErrors = AuthRules.ValidateLogin(request.Email, request.Password);
            if (loginErrors.Count > 0)
            {
                return Results.BadRequest(new { error = loginErrors[0], errors = loginErrors });
            }

            var auth = await tokens.LoginAsync(request.Email.Trim(), request.Password);
            if (auth is null)
            {
                return Results.Json(new { error = "Email or password did not match." }, statusCode: StatusCodes.Status401Unauthorized);
            }

            tokens.WriteCookies(http, auth);
            return Results.Ok(auth);
        });

        api.MapPost("/demo", async (HttpContext http, JwtTokenService tokens) =>
        {
            var auth = await tokens.LoginAsync(DatabaseSeeder.DemoEmail, DatabaseSeeder.DemoPassword);
            if (auth is null)
            {
                return Results.Unauthorized();
            }

            tokens.WriteCookies(http, auth);
            return Results.Ok(auth);
        });

        api.MapPost("/register", async (HttpContext http, JwtTokenService tokens, RegisterRequest request) =>
        {
            var (auth, errors) = await tokens.RegisterAsync(request.Email, request.Password, request.DisplayName);
            if (auth is null)
            {
                return Results.BadRequest(new { error = string.Join(" ", errors), errors });
            }

            tokens.WriteCookies(http, auth);
            return Results.Ok(auth);
        });

        api.MapPost("/refresh", async (HttpContext http, JwtTokenService tokens, RefreshRequest? request) =>
        {
            var refresh = request?.RefreshToken;
            if (string.IsNullOrWhiteSpace(refresh))
            {
                http.Request.Cookies.TryGetValue(AuthCookies.Refresh, out refresh);
            }

            if (string.IsNullOrWhiteSpace(refresh))
            {
                return Results.Unauthorized();
            }

            var auth = await tokens.RefreshAsync(refresh);
            if (auth is null)
            {
                tokens.ClearCookies(http);
                return Results.Unauthorized();
            }

            tokens.WriteCookies(http, auth);
            return Results.Ok(auth);
        });

        api.MapPost("/logout", async (HttpContext http, JwtTokenService tokens, RefreshRequest? request) =>
        {
            var refresh = request?.RefreshToken;
            if (string.IsNullOrWhiteSpace(refresh))
            {
                http.Request.Cookies.TryGetValue(AuthCookies.Refresh, out refresh);
            }

            await tokens.RevokeAsync(refresh);
            tokens.ClearCookies(http);
            return Results.NoContent();
        });

        api.MapGet("/me", async (ICurrentUser current, JwtTokenService tokens) =>
        {
            if (!current.IsAuthenticated || string.IsNullOrWhiteSpace(current.UserId))
            {
                return Results.Unauthorized();
            }

            var user = await tokens.GetUserAsync(current.UserId);
            return user is null ? Results.Unauthorized() : Results.Ok(user);
        }).RequireAuthorization();

        return app;
    }

    public static string? ReadAccessToken(HttpContext http)
    {
        if (http.Items.TryGetValue(AuthCookies.AccessItem, out var issued) && issued is string token && token.Length > 0)
        {
            return token;
        }

        return http.Request.Cookies.TryGetValue(AuthCookies.Access, out var cookie) ? cookie : null;
    }
}
