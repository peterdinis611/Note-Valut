using System.Net.Mail;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;

namespace NoteValut.Infrastructure.Services;

public sealed class NoteShareService(NoteValutDbContext db, IAppEmailSender email) : INoteShareService
{
    public const int PdfMaxBytes = 12 * 1024 * 1024;
    private static readonly Regex TokenPattern = SafeRegex.Create("^[A-Za-z0-9_-]{32,64}$", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex FileSrc = SafeRegex.Create(
        "src=(['\"])/api/files/([0-9a-fA-F-]{36})\\1",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex NoteHref = SafeRegex.Create(
        "href=(['\"])/notes/[^'\"]*\\1",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex BareInput = SafeRegex.Create(
        "<input\\b(?![^>]*\\bdisabled\\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public async Task<NoteShareDto?> GetAsync(string userId, Guid noteId, CancellationToken ct = default)
    {
        var note = await db.Notes.AsNoTracking().FirstOrDefaultAsync(n => n.UserId == userId && n.Id == noteId, ct);
        return note is null || string.IsNullOrWhiteSpace(note.ShareToken) || note.SharedAt is null
            ? null
            : new NoteShareDto(note.ShareToken, note.SharedAt.Value);
    }

    public async Task<NoteShareDto?> PublishAsync(string userId, Guid noteId, bool rotate = false, CancellationToken ct = default)
    {
        var note = await db.Notes.FirstOrDefaultAsync(n => n.UserId == userId && n.Id == noteId, ct);
        if (note is null)
        {
            return null;
        }

        if (!rotate && !string.IsNullOrWhiteSpace(note.ShareToken) && note.SharedAt is { } existing)
        {
            return new NoteShareDto(note.ShareToken, existing);
        }

        note.ShareToken = NewToken();
        note.SharedAt = DateTimeOffset.UtcNow;
        note.UpdatedAt = note.SharedAt.Value;
        await db.SaveChangesAsync(ct);
        return new NoteShareDto(note.ShareToken, note.SharedAt.Value);
    }

    public async Task<bool> RevokeAsync(string userId, Guid noteId, CancellationToken ct = default)
    {
        var note = await db.Notes.FirstOrDefaultAsync(n => n.UserId == userId && n.Id == noteId, ct);
        if (note is null)
        {
            return false;
        }

        note.ShareToken = null;
        note.SharedAt = null;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<SharedNoteDto?> ReadAsync(string token, CancellationToken ct = default)
    {
        if (!IsToken(token))
        {
            return null;
        }

        var note = await db.Notes.AsNoTracking()
            .Include(n => n.Blocks)
            .Include(n => n.Files)
            .FirstOrDefaultAsync(n => n.ShareToken == token, ct);
        if (note is null)
        {
            return null;
        }

        var resolved = NoteHtml.Resolve(note.Content, note.Blocks);
        var synced = NotePageBlocks.ReadSynced(resolved).Select(item => item.Id).Distinct().ToList();
        if (synced.Count > 0)
        {
            var blocks = await db.SyncedBlocks.AsNoTracking()
                .Where(block => block.UserId == note.UserId && synced.Contains(block.Id))
                .ToDictionaryAsync(block => block.Id, block => block.Content, ct);
            resolved = NotePageBlocks.ExpandSynced(resolved, blocks);
        }

        var html = Prepare(NoteHtmlSanitizer.Clean(resolved), token);
        var files = note.Files
            .OrderBy(file => file.CreatedAt)
            .Select(file => new SharedFileDto(file.Id, file.FileName, file.Kind, file.Size))
            .ToList();
        return new SharedNoteDto(
            string.IsNullOrWhiteSpace(note.Title) ? "" : note.Title,
            html,
            note.UpdatedAt,
            files,
            note.Icon,
            note.Cover);
    }

    public async Task SendPdfAsync(
        string userId,
        Guid noteId,
        string emailAddress,
        string senderName,
        string language,
        byte[] pdf,
        CancellationToken ct = default)
    {
        var note = await db.Notes.AsNoTracking().FirstOrDefaultAsync(n => n.UserId == userId && n.Id == noteId, ct);
        if (note is null)
        {
            throw new ValidationException("This page is gone.");
        }

        var to = NormalizeEmail(emailAddress);
        if (pdf is null || pdf.Length < 5 || pdf.Length > PdfMaxBytes || !pdf.AsSpan(0, 4).SequenceEqual("%PDF"u8))
        {
            throw new ValidationException("The PDF could not be sent.");
        }

        var title = string.IsNullOrWhiteSpace(note.Title) ? (language == "sk" ? "Bez názvu" : "Untitled") : note.Title.Trim();
        var from = string.IsNullOrWhiteSpace(senderName) ? "Note-Valut" : senderName.Trim();
        if (from.Length > 80)
        {
            from = from[..80];
        }

        var slovak = language == "sk";
        var subject = slovak ? $"{title} · PDF z Note-Valut" : $"{title} · PDF from Note-Valut";
        var text = slovak
            ? $"{from} vám posiela stránku „{title}“ ako PDF. Súbor je v prílohe."
            : $"{from} sent you the page “{title}” as a PDF. The file is attached.";
        var html = slovak
            ? $"<p>{System.Net.WebUtility.HtmlEncode(from)} vám posiela stránku <strong>{System.Net.WebUtility.HtmlEncode(title)}</strong> ako PDF.</p><p>Súbor je v prílohe.</p>"
            : $"<p>{System.Net.WebUtility.HtmlEncode(from)} sent you the page <strong>{System.Net.WebUtility.HtmlEncode(title)}</strong> as a PDF.</p><p>The file is attached.</p>";
        var fileName = SafePdfName(title);

        await email.SendAsync(new AppEmailMessage(
            to,
            subject,
            html,
            text,
            [new AppEmailAttachment(fileName, "application/pdf", pdf)]), ct);
    }

    public static bool IsToken(string? token) =>
        !string.IsNullOrWhiteSpace(token) && TokenPattern.IsMatch(token);

    private static string Prepare(string html, string token)
    {
        html = FileSrc.Replace(html, match => $"src={match.Groups[1].Value}/read/{token}/files/{match.Groups[2].Value}{match.Groups[1].Value}");
        html = NoteHref.Replace(html, match => $"href={match.Groups[1].Value}#{match.Groups[1].Value}");
        return BareInput.Replace(html, "<input disabled");
    }

    private static string NewToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static string NormalizeEmail(string? emailAddress)
    {
        var value = (emailAddress ?? "").Trim();
        if (value.Length is 0 or > 200)
        {
            throw new ValidationException("Enter a valid email.");
        }

        try
        {
            var parsed = new MailAddress(value);
            if (!string.Equals(parsed.Address, value, StringComparison.OrdinalIgnoreCase) || !value.Contains('@'))
            {
                throw new ValidationException("Enter a valid email.");
            }

            return parsed.Address;
        }
        catch (FormatException)
        {
            throw new ValidationException("Enter a valid email.");
        }
    }

    private static string SafePdfName(string title)
    {
        var cleaned = new string(title.Select(ch => char.IsLetterOrDigit(ch) || ch is ' ' or '-' or '_' ? ch : ' ').ToArray());
        cleaned = SafeRegex.Replace(cleaned, "\\s+", " ").Trim();
        if (cleaned.Length == 0)
        {
            cleaned = "page";
        }

        if (cleaned.Length > 80)
        {
            cleaned = cleaned[..80].Trim();
        }

        return cleaned + ".pdf";
    }
}
