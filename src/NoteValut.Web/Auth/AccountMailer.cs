using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using NoteValut.Application.Abstractions;
using NoteValut.Infrastructure.Email;
using NoteValut.Infrastructure.Identity;
using NoteValut.Web.Localization;

namespace NoteValut.Web.Auth;

public sealed class AccountMailer(
    UserManager<ApplicationUser> users,
    IAppEmailSender email,
    IOptions<EmailOptions> options,
    IHostEnvironment environment,
    ILogger<AccountMailer> logger)
{
    public async Task SendConfirmationAsync(ApplicationUser user, HttpContext http, CancellationToken ct = default)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var lang = LocaleCookie.Read(http);
        var link = $"{PublicBase(http)}/account/confirm-email?userId={Uri.EscapeDataString(user.Id)}&token={Uri.EscapeDataString(encoded)}";
        var name = string.IsNullOrWhiteSpace(user.DisplayName) ? user.Email ?? "" : user.DisplayName;
        var copy = Copy.For(lang, name, link);

        await email.SendAsync(new AppEmailMessage(user.Email ?? string.Empty, copy.Subject, copy.Html, copy.Text), ct);

        if (environment.IsDevelopment())
        {
            logger.LogInformation("Account confirmation link for {Email}: {Link}", user.Email, link);
        }
    }

    public static string DecodeToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return string.Empty;
        }

        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
        }
        catch (Exception)
        {
            return token;
        }
    }

    private string PublicBase(HttpContext http)
    {
        var configured = options.Value.PublicBaseUrl?.Trim().TrimEnd('/');
        if (!string.IsNullOrWhiteSpace(configured)
            && Uri.TryCreate(configured, UriKind.Absolute, out var configuredUri)
            && (configuredUri.Scheme == Uri.UriSchemeHttps || configuredUri.Scheme == Uri.UriSchemeHttp)
            && string.IsNullOrEmpty(configuredUri.UserInfo))
        {
            return configuredUri.GetLeftPart(UriPartial.Authority);
        }

        if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException("Email:PublicBaseUrl must be an absolute http(s) URL.");
        }

        var host = http.Request.Host;
        if (host.Host.Contains('/') || host.Host.Contains('\\') || host.Host.Contains('@'))
        {
            throw new InvalidOperationException("The request host is not valid.");
        }

        return $"{http.Request.Scheme}://{host.Value}";
    }

    private sealed record Copy(string Subject, string Html, string Text)
    {
        public static Copy For(string lang, string name, string link)
        {
            if (lang == "sk")
            {
                return new Copy(
                    "Potvrďte účet Note-Valut",
                    AccountEmailTemplate.Confirmation(lang, name, link),
                    $"Ahoj {name},\n\nPotvrďte účet Note-Valut týmto odkazom:\n{link}\n\nKým e-mail nepotvrdíte, do priestoru sa nedostanete.\n\nAk ste účet nezakladali, túto správu ignorujte.\n");
            }

            return new Copy(
                "Confirm your Note-Valut account",
                AccountEmailTemplate.Confirmation(lang, name, link),
                $"Hi {name},\n\nConfirm your Note-Valut account with this link:\n{link}\n\nUntil this email is confirmed, the vault stays closed.\n\nIf you did not create this account, ignore this message.\n");
        }
    }
}
