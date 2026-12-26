using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Validation;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Identity;
using NoteValut.Web.Localization;

namespace NoteValut.Web.Auth;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/account/login", async (
            HttpContext http,
            JwtTokenService tokens,
            [FromForm] string email,
            [FromForm] string password,
            [FromForm] string? next) =>
        {
            var loginErrors = AuthRules.ValidateLogin(email, password);
            if (loginErrors.Count > 0)
            {
                var code = loginErrors.Any(error => error.Contains("valid email", StringComparison.OrdinalIgnoreCase))
                    ? "email"
                    : "missing";
                return Results.Redirect($"/login?error={code}");
            }

            var attempt = await tokens.TryLoginAsync(email.Trim(), password);
            if (attempt.Locked)
            {
                return Results.Redirect("/login?error=locked");
            }

            if (attempt.Unconfirmed)
            {
                return Results.Redirect($"/login?error=confirm&email={Uri.EscapeDataString(email.Trim())}");
            }

            if (attempt.Auth is null)
            {
                return Results.Redirect("/login?error=1");
            }

            tokens.WriteCookies(http, attempt.Auth);
            if (!attempt.Auth.User.OnboardingCompleted)
            {
                return Results.Redirect("/onboarding");
            }

            return Results.Redirect(SafeNext(next) ?? "/dashboard");
        }).RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Auth);

        app.MapGet("/account/entra", (Microsoft.Extensions.Options.IOptions<EntraOptions> entra) =>
        {
            if (!entra.Value.IsConfigured)
            {
                return Results.Redirect("/login?error=entra-off");
            }

            return Results.Challenge(
                new Microsoft.AspNetCore.Authentication.AuthenticationProperties { RedirectUri = "/account/entra/complete" },
                [EntraAuthentication.Scheme]);
        }).RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Auth);

        app.MapGet("/account/entra/complete", async (
            HttpContext http,
            JwtTokenService tokens,
            Microsoft.Extensions.Options.IOptions<EntraOptions> entraOptions) =>
        {
            if (!entraOptions.Value.IsConfigured)
            {
                return Results.Redirect("/login?error=entra-off");
            }

            var entra = await http.AuthenticateAsync(EntraAuthentication.CookieScheme);
            if (!entra.Succeeded || entra.Principal is null)
            {
                return Results.Redirect("/login?error=entra");
            }

            var key = EntraClaims.ProviderKey(entra.Principal);
            var email = EntraClaims.Email(entra.Principal);
            var result = await tokens.SignInFromEntraAsync(key ?? "", email ?? "", EntraClaims.DisplayName(entra.Principal));
            await http.SignOutAsync(EntraAuthentication.CookieScheme);
            if (result.Auth is null)
            {
                return Results.Redirect($"/login?error={result.Error ?? "entra"}");
            }

            tokens.WriteCookies(http, result.Auth);
            return Results.Redirect(result.Auth.User.OnboardingCompleted ? "/dashboard" : "/onboarding");
        }).RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Auth);

        app.MapPost("/account/demo", async (HttpContext http, JwtTokenService tokens) =>
        {
            var auth = await tokens.LoginAsync(DatabaseSeeder.DemoEmail, DatabaseSeeder.DemoPassword);
            if (auth is null)
            {
                return Results.Redirect("/login?error=1");
            }

            tokens.WriteCookies(http, auth);
            return Results.Redirect("/dashboard");
        }).RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Auth);

        app.MapPost("/account/register", async (
            HttpContext http,
            JwtTokenService tokens,
            AccountMailer mailer,
            IAccountInviteService invites,
            NoteValutDbContext db,
            [FromForm] string email,
            [FromForm] string password,
            [FromForm] string? displayName,
            [FromForm] string? invite) =>
        {
            var open = await invites.FindOpenAsync(invite);
            if (!string.IsNullOrWhiteSpace(invite) && open is null)
            {
                return Results.Redirect("/register?error=invite");
            }

            if (open is not null && !string.Equals(open.Email, email.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return Results.Redirect($"/register?invite={Uri.EscapeDataString(open.Token)}&error=invite");
            }

            var (user, errors) = await tokens.RegisterAsync(email, password, displayName);
            if (user is null)
            {
                var back = open is null ? "/register" : $"/register?invite={Uri.EscapeDataString(open.Token)}";
                return Results.Redirect($"{back}{(back.Contains('?') ? "&" : "?")}error={AuthRules.RegisterErrorCode(errors)}");
            }

            if (open is not null)
            {
                await invites.AcceptAsync(open.Token, user.Id, user.Email ?? email.Trim());
                await DatabaseSeeder.EnsureStarterWorkspaceAsync(db, user.Id);
                return Results.Redirect("/login?confirmed=1");
            }

            var sent = await TrySendConfirmationAsync(mailer, user, http);
            return Results.Redirect(CheckEmailPath(user.Email ?? email.Trim(), sent));
        }).RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Auth);

        app.MapGet("/account/confirm-email", async (
            JwtTokenService tokens,
            NoteValutDbContext db,
            string? userId,
            string? token) =>
        {
            var confirmed = await tokens.ConfirmEmailAsync(userId ?? "", AccountMailer.DecodeToken(token));
            if (confirmed && !string.IsNullOrWhiteSpace(userId))
            {
                await DatabaseSeeder.EnsureStarterWorkspaceAsync(db, userId);
            }

            return Results.Redirect(confirmed ? "/login?confirmed=1" : "/confirm-email?status=invalid");
        }).RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Auth);

        app.MapPost("/account/resend-confirmation", async (
            HttpContext http,
            JwtTokenService tokens,
            AccountMailer mailer,
            [FromForm] string email) =>
        {
            var resendErrors = AuthRules.ValidateResend(email);
            if (resendErrors.Count > 0)
            {
                return Results.Redirect($"/register/check-email?email={Uri.EscapeDataString(email ?? "")}&sent=0");
            }

            var user = await tokens.FindByEmailAsync(email);
            var sent = true;
            if (user is not null && !user.EmailConfirmed)
            {
                sent = await TrySendConfirmationAsync(mailer, user, http);
            }

            var address = string.IsNullOrWhiteSpace(email) ? "" : email.Trim();
            return Results.Redirect($"{CheckEmailPath(address, sent)}&resent=1");
        }).RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Auth);

        app.MapPost("/account/logout", async (HttpContext http, JwtTokenService tokens) =>
        {
            http.Request.Cookies.TryGetValue(AuthCookies.Refresh, out var refresh);
            await tokens.RevokeAsync(refresh);
            tokens.ClearCookies(http);
            return Results.Redirect("/");
        }).RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Auth);

        app.MapPost("/account/logout-all", async (HttpContext http, JwtTokenService tokens, ICurrentUser current) =>
        {
            if (!current.IsAuthenticated || string.IsNullOrWhiteSpace(current.UserId))
            {
                return Results.Redirect("/login");
            }

            await tokens.SignOutEverywhereAsync(current.UserId);
            tokens.ClearCookies(http);
            return Results.Redirect("/login");
        }).RequireAuthorization().RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Auth);

        app.MapPost("/account/forgot", async (
            HttpContext http,
            JwtTokenService tokens,
            AccountMailer mailer,
            [FromForm] string email) =>
        {
            var user = await tokens.FindResettableAsync(email ?? "");
            if (user is not null)
            {
                await TrySendResetAsync(mailer, user, http);
            }

            return Results.Redirect($"/forgot-password?sent=1&email={Uri.EscapeDataString((email ?? "").Trim())}");
        }).RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Auth);

        app.MapPost("/account/reset", async (
            JwtTokenService tokens,
            [FromForm] string userId,
            [FromForm] string token,
            [FromForm] string? password,
            [FromForm] string? confirmPassword) =>
        {
            var errors = await tokens.ResetPasswordAsync(userId ?? "", AccountMailer.DecodeToken(token), password, confirmPassword);
            if (errors.Count > 0)
            {
                var code = errors.Any(error => error.Contains("do not match", StringComparison.OrdinalIgnoreCase)) ? "mismatch"
                    : errors.Any(error => error.Contains("invalid or expired", StringComparison.OrdinalIgnoreCase)) ? "invalid"
                    : "password";
                return Results.Redirect($"/reset-password?userId={Uri.EscapeDataString(userId ?? "")}&token={Uri.EscapeDataString(token ?? "")}&error={code}");
            }

            return Results.Redirect("/login?reset=1");
        }).RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Auth);

        app.MapPost("/account/delete", async (
            HttpContext http,
            JwtTokenService tokens,
            IAccountDeletionService deletion,
            NoteValut.Logs.IAppLogStore logs,
            ICurrentUser current,
            [FromForm] string? password,
            [FromForm] string? confirmEmail) =>
        {
            if (!current.IsAuthenticated || string.IsNullOrWhiteSpace(current.UserId))
            {
                return Results.Redirect("/login");
            }

            var errors = await deletion.DeleteAsync(current.UserId, password, confirmEmail);
            if (errors.Count > 0)
            {
                var code = errors.Any(error => error.Contains("demo", StringComparison.OrdinalIgnoreCase)) ? "demo-delete"
                    : errors.Any(error => error.Contains("SuperAdmin", StringComparison.OrdinalIgnoreCase)) ? "last-admin"
                    : errors.Any(error => error.Contains("email", StringComparison.OrdinalIgnoreCase)) ? "delete-email"
                    : "current";
                return Results.Redirect($"/settings?area=account&error={code}");
            }

            logs.Clear(current.UserId);
            tokens.ClearCookies(http);
            return Results.Redirect("/login?deleted=1");
        }).RequireAuthorization().RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Auth);

        app.MapPost("/account/profile", async (
            HttpContext http,
            JwtTokenService tokens,
            ICurrentUser current,
            [FromForm] string? displayName,
            [FromForm] string? jobTitle,
            [FromForm] string? bio,
            [FromForm] string? city,
            [FromForm] string? clockFormat) =>
        {
            if (!current.IsAuthenticated || string.IsNullOrWhiteSpace(current.UserId))
            {
                return Results.Redirect("/login");
            }

            var errors = await tokens.UpdateProfileAsync(current.UserId, displayName, jobTitle, bio, city, clockFormat);
            if (errors.Count > 0)
            {
                var code = errors.Any(error => error.Contains("name", StringComparison.OrdinalIgnoreCase)) ? "name" : "profile";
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
            return Results.Redirect("/settings?area=account&saved=profile");
        }).RequireAuthorization().RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Auth);

        app.MapPost("/account/reminders", async (
            HttpContext http,
            JwtTokenService tokens,
            ICurrentUser current,
            [FromForm] bool reminderEmail) =>
        {
            if (!current.IsAuthenticated || string.IsNullOrWhiteSpace(current.UserId))
            {
                return Results.Redirect("/login");
            }

            var errors = await tokens.SetReminderEmailAsync(current.UserId, reminderEmail);
            if (errors.Count > 0)
            {
                return Results.Redirect("/settings?area=account&error=profile");
            }

            return Results.Redirect("/settings?area=account&saved=reminders");
        }).RequireAuthorization().RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Auth);

        app.MapPost("/account/inbox", async (
            HttpContext http,
            JwtTokenService tokens,
            ICurrentUser current,
            [FromForm] bool inboxEmail = false,
            [FromForm] bool inboxBrowser = false) =>
        {
            if (!current.IsAuthenticated || string.IsNullOrWhiteSpace(current.UserId))
            {
                return Results.Redirect("/login");
            }

            var errors = await tokens.SetInboxPrefsAsync(current.UserId, inboxEmail, inboxBrowser);
            if (errors.Count > 0)
            {
                return Results.Redirect("/settings?area=account&error=profile");
            }

            return Results.Redirect("/settings?area=account&saved=inbox");
        }).RequireAuthorization().RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Auth);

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
        }).RequireAuthorization().RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Auth);

        var api = app.MapGroup("/api/auth").RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Auth);

        api.MapPost("/login", async (HttpContext http, JwtTokenService tokens, LoginRequest request) =>
        {
            var loginErrors = AuthRules.ValidateLogin(request.Email, request.Password);
            if (loginErrors.Count > 0)
            {
                return Results.BadRequest(new { error = loginErrors[0], errors = loginErrors });
            }

            var attempt = await tokens.TryLoginAsync(request.Email.Trim(), request.Password);
            if (attempt.Locked)
            {
                return Results.Json(
                    new { error = "This account is locked for a few minutes after failed sign-in attempts.", code = "locked" },
                    statusCode: StatusCodes.Status423Locked);
            }

            if (attempt.Unconfirmed)
            {
                return Results.Json(
                    new { error = "Confirm your email before signing in.", code = "unconfirmed" },
                    statusCode: StatusCodes.Status403Forbidden);
            }

            if (attempt.Auth is null)
            {
                return Results.Json(new { error = "Email or password did not match." }, statusCode: StatusCodes.Status401Unauthorized);
            }

            tokens.WriteCookies(http, attempt.Auth);
            return Results.Ok(attempt.Auth);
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

        api.MapPost("/register", async (HttpContext http, JwtTokenService tokens, AccountMailer mailer, RegisterRequest request) =>
        {
            var (user, errors) = await tokens.RegisterAsync(request.Email, request.Password, request.DisplayName);
            if (user is null)
            {
                return Results.BadRequest(new { error = string.Join(" ", errors), errors });
            }

            var sent = await TrySendConfirmationAsync(mailer, user, http);
            return Results.Json(
                new RegisterPendingResponse(true, user.Email ?? request.Email.Trim(), sent),
                statusCode: StatusCodes.Status202Accepted);
        });

        api.MapGet("/confirm-email", async (JwtTokenService tokens, NoteValutDbContext db, string? userId, string? token) =>
        {
            var confirmed = await tokens.ConfirmEmailAsync(userId ?? "", AccountMailer.DecodeToken(token));
            if (confirmed && !string.IsNullOrWhiteSpace(userId))
            {
                await DatabaseSeeder.EnsureStarterWorkspaceAsync(db, userId);
            }

            return confirmed
                ? Results.Ok(new { confirmed = true })
                : Results.BadRequest(new { error = "That confirmation link is invalid or expired." });
        });

        api.MapPost("/resend-confirmation", async (HttpContext http, JwtTokenService tokens, AccountMailer mailer, ResendConfirmationRequest request) =>
        {
            var resendErrors = AuthRules.ValidateResend(request.Email);
            if (resendErrors.Count > 0)
            {
                return Results.BadRequest(new { error = resendErrors[0], errors = resendErrors });
            }

            var user = await tokens.FindByEmailAsync(request.Email);
            var sent = true;
            if (user is not null && !user.EmailConfirmed)
            {
                sent = await TrySendConfirmationAsync(mailer, user, http);
            }

            return sent
                ? Results.Ok(new { sent = true })
                : Results.Json(new { error = "Could not send the confirmation email." }, statusCode: StatusCodes.Status503ServiceUnavailable);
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

        api.MapPost("/onboarding", async (
            HttpContext http,
            JwtTokenService tokens,
            ICurrentUser current,
            OnboardingRequest request) =>
        {
            if (!current.IsAuthenticated || string.IsNullOrWhiteSpace(current.UserId))
            {
                return Results.Unauthorized();
            }

            var errors = await tokens.CompleteOnboardingAsync(current.UserId, request);
            if (errors.Count > 0)
            {
                return Results.BadRequest(new { error = errors[0], errors });
            }

            http.Request.Cookies.TryGetValue(AuthCookies.Refresh, out var refresh);
            var auth = await tokens.ReissueAsync(current.UserId, refresh);
            if (auth is null)
            {
                tokens.ClearCookies(http);
                return Results.Unauthorized();
            }

            tokens.WriteCookies(http, auth);
            LocaleCookie.Write(http.Response, request.Language == "sk" ? "sk" : "en");
            return Results.Ok(auth);
        }).RequireAuthorization().DisableAntiforgery();

        api.MapPost("/profile", async (
            HttpContext http,
            JwtTokenService tokens,
            ICurrentUser current,
            ProfileUpdateRequest request) =>
        {
            if (!current.IsAuthenticated || string.IsNullOrWhiteSpace(current.UserId))
            {
                return Results.Unauthorized();
            }

            var errors = await tokens.UpdateProfileAsync(
                current.UserId,
                request.DisplayName,
                request.JobTitle,
                request.Bio,
                request.City,
                request.ClockFormat);
            if (errors.Count > 0)
            {
                return Results.BadRequest(new { error = errors[0], errors });
            }

            http.Request.Cookies.TryGetValue(AuthCookies.Refresh, out var refresh);
            var auth = await tokens.ReissueAsync(current.UserId, refresh);
            if (auth is null)
            {
                tokens.ClearCookies(http);
                return Results.Unauthorized();
            }

            tokens.WriteCookies(http, auth);
            return Results.Ok(auth);
        }).RequireAuthorization().DisableAntiforgery();

        api.MapGet("/me", async (ICurrentUser current, JwtTokenService tokens) =>
        {
            if (!current.IsAuthenticated || string.IsNullOrWhiteSpace(current.UserId))
            {
                return Results.Unauthorized();
            }

            var user = await tokens.GetUserAsync(current.UserId);
            return user is null ? Results.Unauthorized() : Results.Ok(user);
        }).RequireAuthorization();

        api.MapPost("/logout-all", async (HttpContext http, JwtTokenService tokens, ICurrentUser current) =>
        {
            if (!current.IsAuthenticated || string.IsNullOrWhiteSpace(current.UserId))
            {
                return Results.Unauthorized();
            }

            await tokens.SignOutEverywhereAsync(current.UserId);
            tokens.ClearCookies(http);
            return Results.NoContent();
        }).RequireAuthorization().DisableAntiforgery();

        api.MapPost("/forgot", async (HttpContext http, JwtTokenService tokens, AccountMailer mailer, ForgotPasswordRequest request) =>
        {
            var user = await tokens.FindResettableAsync(request.Email ?? "");
            if (user is not null)
            {
                await TrySendResetAsync(mailer, user, http);
            }

            return Results.Ok(new { sent = true });
        });

        api.MapPost("/reset", async (JwtTokenService tokens, ResetPasswordRequest request) =>
        {
            var errors = await tokens.ResetPasswordAsync(request.UserId, AccountMailer.DecodeToken(request.Token), request.Password, request.ConfirmPassword);
            return errors.Count == 0
                ? Results.Ok(new { reset = true })
                : Results.BadRequest(new { error = errors[0], errors });
        });

        api.MapPost("/delete", async (
            HttpContext http,
            JwtTokenService tokens,
            IAccountDeletionService deletion,
            NoteValut.Logs.IAppLogStore logs,
            ICurrentUser current,
            DeleteAccountRequest request) =>
        {
            if (!current.IsAuthenticated || string.IsNullOrWhiteSpace(current.UserId))
            {
                return Results.Unauthorized();
            }

            var errors = await deletion.DeleteAsync(current.UserId, request.Password, request.ConfirmEmail);
            if (errors.Count > 0)
            {
                return Results.BadRequest(new { error = errors[0], errors });
            }

            logs.Clear(current.UserId);
            tokens.ClearCookies(http);
            return Results.NoContent();
        }).RequireAuthorization().DisableAntiforgery();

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

    private static async Task TrySendResetAsync(AccountMailer mailer, ApplicationUser user, HttpContext http)
    {
        try
        {
            await mailer.SendResetAsync(user, http, http.RequestAborted);
        }
        catch (Exception ex)
        {
            http.RequestServices.GetRequiredService<ILoggerFactory>()
                .CreateLogger("NoteValut.Web.Auth")
                .LogError(ex, "Could not send password reset email to {Email}", user.Email);
        }
    }

    private static async Task<bool> TrySendConfirmationAsync(AccountMailer mailer, ApplicationUser user, HttpContext http)
    {
        try
        {
            await mailer.SendConfirmationAsync(user, http, http.RequestAborted);
            return true;
        }
        catch (Exception ex)
        {
            http.RequestServices.GetRequiredService<ILoggerFactory>()
                .CreateLogger("NoteValut.Web.Auth")
                .LogError(ex, "Could not send confirmation email to {Email}", user.Email);
            return false;
        }
    }

    private static string CheckEmailPath(string email, bool sent) =>
        $"/register/check-email?email={Uri.EscapeDataString(email)}&sent={(sent ? "1" : "0")}";

    private static string? SafeNext(string? next) =>
        !string.IsNullOrWhiteSpace(next) && next.StartsWith('/') && !next.StartsWith("//") && !next.Contains('\\')
            ? next
            : null;
}
