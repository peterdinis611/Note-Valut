using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;

namespace NoteValut.Infrastructure.Services;

public sealed class NoteFileService(NoteValutDbContext db, IHostEnvironment env, IContentShareService shares) : INoteFileService
{
    public const long MaxBytes = 12 * 1024 * 1024;
    public const int MaxFiles = 40;

    private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".webp",
        ".mp4", ".webm", ".ogg", ".ogv", ".mov", ".m4v",
        ".mp3", ".wav", ".m4a", ".aac", ".flac",
        ".pdf", ".xlsx", ".xls", ".csv", ".xml", ".txt", ".md", ".json",
        ".zip", ".docx"
    };

    public async Task<IReadOnlyList<NoteFileDto>> ListAsync(string userId, Guid noteId, CancellationToken ct = default)
    {
        await EnsureNoteAsync(userId, noteId, ct);
        var files = await db.NoteFiles.AsNoTracking()
            .Where(f => f.UserId == userId && f.NoteId == noteId)
            .ToListAsync(ct);
        return files.OrderBy(f => f.CreatedAt).Select(Map).ToList();
    }

    public async Task<NoteFileDto> AddAsync(string userId, Guid noteId, string fileName, string? contentType, Stream content, long size, CancellationToken ct = default)
    {
        await EnsureNoteAsync(userId, noteId, ct);
        var safeName = SafeName(fileName);
        var extension = Path.GetExtension(safeName);
        if (string.IsNullOrWhiteSpace(extension) || !Allowed.Contains(extension))
        {
            throw new ValidationException("That file type cannot be attached.");
        }

        if (size <= 0 || size > MaxBytes)
        {
            throw new ValidationException("A file can be at most 12 MB.");
        }

        var count = await db.NoteFiles.CountAsync(f => f.UserId == userId && f.NoteId == noteId, ct);
        if (count >= MaxFiles)
        {
            throw new ValidationException("A page can hold at most 40 files.");
        }

        await using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        if (buffer.Length <= 0 || buffer.Length > MaxBytes)
        {
            throw new ValidationException("A file can be at most 12 MB.");
        }

        buffer.Position = 0;
        EnsureContentMatches(extension, buffer);
        buffer.Position = 0;

        var file = new NoteFile
        {
            UserId = userId,
            NoteId = noteId,
            FileName = safeName,
            ContentType = SafeType(contentType, extension),
            Size = buffer.Length,
            Kind = KindOf(extension)
        };

        var path = PathFor(userId, file.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using (var output = File.Create(path))
        {
            await buffer.CopyToAsync(output, ct);
        }

        db.NoteFiles.Add(file);
        var note = await db.Notes.FirstAsync(n => n.Id == noteId, ct);
        note.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(file);
    }

    public async Task<NoteFileOpen?> OpenAsync(string userId, Guid fileId, CancellationToken ct = default)
    {
        var file = await db.NoteFiles.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fileId, ct);
        if (file is null || (file.UserId != userId && !await shares.CanOpenNoteFileAsync(userId, fileId, ct)))
        {
            return null;
        }

        return Open(file);
    }

    public async Task<NoteFileOpen?> OpenSharedAsync(string token, Guid fileId, CancellationToken ct = default)
    {
        if (!NoteShareService.IsToken(token))
        {
            return null;
        }

        var note = await db.Notes.AsNoTracking().FirstOrDefaultAsync(n => n.ShareToken == token, ct);
        if (note is null)
        {
            return null;
        }

        var file = await db.NoteFiles.AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == fileId && f.NoteId == note.Id && f.UserId == note.UserId, ct);
        return Open(file);
    }

    private NoteFileOpen? Open(NoteFile? file)
    {
        if (file is null)
        {
            return null;
        }

        var path = PathFor(file.UserId, file.Id);
        if (!File.Exists(path))
        {
            return null;
        }

        return new NoteFileOpen
        {
            File = Map(file),
            Content = File.OpenRead(path)
        };
    }

    public async Task<bool> DeleteAsync(string userId, Guid fileId, CancellationToken ct = default)
    {
        var file = await db.NoteFiles.FirstOrDefaultAsync(f => f.UserId == userId && f.Id == fileId, ct);
        if (file is null)
        {
            return false;
        }

        var note = await db.Notes.FirstOrDefaultAsync(item => item.UserId == userId && item.Id == file.NoteId, ct);
        if (note is not null && NoteValut.Application.Validation.NoteAppearance.CoverFileId(note.Cover) == file.Id)
        {
            note.Cover = null;
            note.UpdatedAt = DateTimeOffset.UtcNow;
        }

        db.NoteFiles.Remove(file);
        await db.SaveChangesAsync(ct);
        TryDelete(PathFor(userId, file.Id));
        return true;
    }

    public async Task DeleteForNoteAsync(string userId, Guid noteId, CancellationToken ct = default)
    {
        var files = await db.NoteFiles.IgnoreQueryFilters().Where(f => f.UserId == userId && f.NoteId == noteId).ToListAsync(ct);
        foreach (var file in files)
        {
            TryDelete(PathFor(userId, file.Id));
        }

        if (files.Count > 0)
        {
            db.NoteFiles.RemoveRange(files);
            await db.SaveChangesAsync(ct);
        }
    }

    public static string KindOf(string extension) => extension.ToLowerInvariant() switch
    {
        ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" => "image",
        ".mp4" or ".webm" or ".ogv" or ".mov" or ".m4v" => "video",
        ".mp3" or ".wav" or ".m4a" or ".aac" or ".flac" or ".ogg" => "audio",
        ".pdf" => "pdf",
        ".xlsx" or ".xls" => "sheet",
        ".csv" => "csv",
        ".xml" => "xml",
        ".txt" or ".md" or ".json" => "text",
        ".zip" or ".docx" => "file",
        _ => "file"
    };

    private static void EnsureContentMatches(string extension, Stream content)
    {
        Span<byte> header = stackalloc byte[16];
        var read = content.Read(header);
        var kind = extension.ToLowerInvariant();
        var ok = kind switch
        {
            ".png" => read >= 8 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47,
            ".jpg" or ".jpeg" => read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".gif" => read >= 6 && header[0] == (byte)'G' && header[1] == (byte)'I' && header[2] == (byte)'F',
            ".webp" => read >= 12 && header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F'
                       && header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P',
            ".pdf" => read >= 4 && header[0] == (byte)'%' && header[1] == (byte)'P' && header[2] == (byte)'D' && header[3] == (byte)'F',
            ".zip" or ".docx" or ".xlsx" => read >= 2 && header[0] == (byte)'P' && header[1] == (byte)'K',
            ".xls" => read >= 8 && header[0] == 0xD0 && header[1] == 0xCF && header[2] == 0x11 && header[3] == 0xE0,
            ".mp4" or ".m4v" or ".mov" => read >= 8 && header[4] == (byte)'f' && header[5] == (byte)'t' && header[6] == (byte)'y' && header[7] == (byte)'p',
            ".webm" => read >= 4 && header[0] == 0x1A && header[1] == 0x45 && header[2] == 0xDF && header[3] == 0xA3,
            ".ogg" or ".ogv" => read >= 4 && header[0] == (byte)'O' && header[1] == (byte)'g' && header[2] == (byte)'g' && header[3] == (byte)'S',
            ".mp3" => read >= 3 && ((header[0] == (byte)'I' && header[1] == (byte)'D' && header[2] == (byte)'3') || (header[0] == 0xFF && (header[1] & 0xE0) == 0xE0)),
            ".wav" => read >= 12 && header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F',
            ".m4a" => read >= 8 && header[4] == (byte)'f' && header[5] == (byte)'t' && header[6] == (byte)'y' && header[7] == (byte)'p',
            ".aac" => read >= 2 && header[0] == 0xFF && (header[1] & 0xF0) == 0xF0,
            ".flac" => read >= 4 && header[0] == (byte)'f' && header[1] == (byte)'L' && header[2] == (byte)'a' && header[3] == (byte)'C',
            ".txt" or ".md" or ".csv" or ".json" or ".xml" => LooksLikeText(header[..read]),
            _ => false
        };

        if (!ok)
        {
            throw new ValidationException("That file type cannot be attached.");
        }
    }

    private static bool LooksLikeText(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 2 && header[0] == (byte)'M' && header[1] == (byte)'Z')
        {
            return false;
        }

        foreach (var value in header)
        {
            if (value == 0)
            {
                return false;
            }
        }

        return header.Length > 0;
    }

    private async Task EnsureNoteAsync(string userId, Guid noteId, CancellationToken ct)
    {
        if (!await db.Notes.AnyAsync(n => n.UserId == userId && n.Id == noteId, ct))
        {
            throw new ValidationException("This page is gone.");
        }
    }

    private string PathFor(string userId, Guid fileId)
    {
        var safeUser = string.Concat(userId.Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_'));
        return Path.Combine(env.ContentRootPath, "App_Data", "files", safeUser, fileId.ToString("N"));
    }

    private static string SafeName(string? fileName)
    {
        var name = Path.GetFileName(fileName ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ValidationException("The file needs a name.");
        }

        foreach (var ch in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(ch, '-');
        }

        return name.Length > 180 ? name[..180] : name;
    }

    private static string SafeType(string? contentType, string extension)
    {
        _ = contentType;
        var mapped = extension.ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".mp4" or ".m4v" => "video/mp4",
            ".webm" => "video/webm",
            ".ogg" => "audio/ogg",
            ".ogv" => "video/ogg",
            ".mp3" => "audio/mpeg",
            ".wav" => "audio/wav",
            ".m4a" => "audio/mp4",
            ".aac" => "audio/aac",
            ".flac" => "audio/flac",
            ".mov" => "video/quicktime",
            ".pdf" => "application/pdf",
            ".csv" => "text/csv",
            ".xml" => "application/xml",
            ".txt" or ".md" => "text/plain",
            ".json" => "application/json",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ".xls" => "application/vnd.ms-excel",
            ".zip" => "application/zip",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            _ => "application/octet-stream"
        };

        return mapped;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
    }

    private static NoteFileDto Map(NoteFile file) => new(
        file.Id, file.NoteId, file.FileName, file.ContentType, file.Size, file.Kind, file.CreatedAt);
}
