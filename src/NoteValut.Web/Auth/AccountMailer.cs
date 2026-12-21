using System.Net;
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
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        return $"{http.Request.Scheme}://{http.Request.Host.Value}";
    }

    private sealed record Copy(string Subject, string Html, string Text)
    {
        public static Copy For(string lang, string name, string link)
        {
            var safeName = WebUtility.HtmlEncode(name);
            var safeLink = WebUtility.HtmlEncode(link);
            if (lang == "sk")
            {
                return new Copy(
                    "Potvrďte účet Note-Valut",
                    RenderHtml(
                        "Potvrďte účet",
                        $"Ahoj {safeName},",
                        "kliknite na tlačidlo a účet sa odomkne. Kým e-mail nepotvrdíte, do priestoru sa nedostanete.",
                        "Potvrdiť účet",
                        safeLink,
                        "Ak ste účet nezakladali, túto správu ignorujte."),
                    $"Ahoj {name},\n\nPotvrďte účet Note-Valut týmto odkazom:\n{link}\n\nKým e-mail nepotvrdíte, do priestoru sa nedostanete.\n\nAk ste účet nezakladali, túto správu ignorujte.\n");
            }

            return new Copy(
                "Confirm your Note-Valut account",
                RenderHtml(
                    "Confirm your account",
                    $"Hi {safeName},",
                    "Use the button to unlock the workspace. Until this email is confirmed, the vault stays closed.",
                    "Confirm account",
                    safeLink,
                    "If you did not create this account, ignore this message."),
                $"Hi {name},\n\nConfirm your Note-Valut account with this link:\n{link}\n\nUntil this email is confirmed, the vault stays closed.\n\nIf you did not create this account, ignore this message.\n");
        }

        private static string RenderHtml(string title, string hello, string lead, string action, string link, string ignore) =>
            "<!DOCTYPE html><html><body style=\"margin:0;padding:32px;background:#f4efe6;color:#1a1714;font-family:Georgia,serif;\">" +
            "<div style=\"max-width:480px;margin:0 auto;padding:28px;border:1px solid #ddd4c6;border-radius:8px 18px 8px 18px;background:#fffaf3;\">" +
            "<p style=\"margin:0 0 8px;font-family:Figtree,Helvetica,sans-serif;font-size:13px;letter-spacing:.08em;text-transform:uppercase;color:#8a8176;\">Note-Valut</p>" +
            $"<h1 style=\"margin:0 0 16px;font-size:28px;letter-spacing:-.04em;\">{title}</h1>" +
            $"<p style=\"margin:0 0 12px;font-family:Figtree,Helvetica,sans-serif;line-height:1.5;\">{hello}</p>" +
            $"<p style=\"margin:0 0 24px;font-family:Figtree,Helvetica,sans-serif;line-height:1.5;\">{lead}</p>" +
            $"<p style=\"margin:0 0 24px;\"><a href=\"{link}\" style=\"display:inline-block;padding:12px 18px;border-radius:999px;background:#1a1714;color:#fffaf3;text-decoration:none;font-family:Figtree,Helvetica,sans-serif;font-weight:700;\">{action}</a></p>" +
            $"<p style=\"margin:0 0 12px;font-family:Figtree,Helvetica,sans-serif;font-size:13px;line-height:1.5;color:#8a8176;word-break:break-all;\">{link}</p>" +
            $"<p style=\"margin:0;font-family:Figtree,Helvetica,sans-serif;font-size:13px;line-height:1.5;color:#8a8176;\">{ignore}</p>" +
            "</div></body></html>";
    }
}
