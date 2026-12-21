using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NoteValut.Application.Abstractions;

namespace NoteValut.Infrastructure.Email;

public sealed class SmtpEmailSender(
    IOptions<EmailOptions> options,
    IHostEnvironment environment,
    ILogger<SmtpEmailSender> logger) : IAppEmailSender
{
    public async Task SendAsync(AppEmailMessage message, CancellationToken ct = default)
    {
        var settings = options.Value;
        using var mail = Build(message, settings.From);

        if (!string.IsNullOrWhiteSpace(settings.SmtpHost))
        {
            using var client = new SmtpClient(settings.SmtpHost, settings.SmtpPort)
            {
                EnableSsl = settings.UseStartTls,
                DeliveryMethod = SmtpDeliveryMethod.Network
            };
            if (!string.IsNullOrWhiteSpace(settings.UserName))
            {
                client.Credentials = new NetworkCredential(settings.UserName, settings.Password);
            }

            await client.SendMailAsync(mail, ct);
            logger.LogInformation("Sent email {Subject} to {To}", message.Subject, message.To);
            return;
        }

        if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException("Email:SmtpHost must be configured before Note-Valut can send mail.");
        }

        var directory = Path.IsPathRooted(settings.PickupDirectory)
            ? settings.PickupDirectory
            : Path.Combine(environment.ContentRootPath, settings.PickupDirectory);
        Directory.CreateDirectory(directory);

        var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmssfff");
        var safeTo = string.Concat(message.To.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_'));
        var path = Path.Combine(directory, $"{stamp}-{safeTo}.eml");
        await File.WriteAllTextAsync(path, RenderPickup(mail, message), ct);
        logger.LogInformation("Wrote development email {Subject} for {To} to {Path}", message.Subject, message.To, path);
    }

    private static MailMessage Build(AppEmailMessage message, string from)
    {
        var mail = new MailMessage
        {
            From = new MailAddress(from),
            Subject = message.Subject,
            Body = message.TextBody,
            IsBodyHtml = false
        };
        mail.To.Add(message.To);
        mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(message.TextBody, null, "text/plain"));
        mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(message.HtmlBody, null, "text/html"));
        return mail;
    }

    private static string RenderPickup(MailMessage mail, AppEmailMessage message)
    {
        var boundary = "nv-" + Guid.NewGuid().ToString("N");
        return
            $"From: {mail.From}\r\n" +
            $"To: {message.To}\r\n" +
            $"Subject: {message.Subject}\r\n" +
            "MIME-Version: 1.0\r\n" +
            $"Content-Type: multipart/alternative; boundary=\"{boundary}\"\r\n" +
            "\r\n" +
            $"--{boundary}\r\n" +
            "Content-Type: text/plain; charset=utf-8\r\n" +
            "\r\n" +
            message.TextBody +
            "\r\n" +
            $"--{boundary}\r\n" +
            "Content-Type: text/html; charset=utf-8\r\n" +
            "\r\n" +
            message.HtmlBody +
            "\r\n" +
            $"--{boundary}--\r\n";
    }
}
