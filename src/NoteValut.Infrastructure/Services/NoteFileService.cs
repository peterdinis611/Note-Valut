using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;

namespace NoteValut.Infrastructure.Services;

public sealed class NoteFileService(NoteValutDbContext db, IHostEnvironment env) : INoteFileService
{
    public const long MaxBytes = 12 * 1024 * 1024;
    public const int MaxFiles = 40;

    private static readonly HashSet<string> Blocked = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".bat", ".cmd", ".com", ".msi", ".scr", ".js", ".mjs", ".html", ".htm", ".sh", ".ps1"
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
        if (string.IsNullOrWhiteSpace(extension) || Blocked.Contains(extension))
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

        var file = new NoteFile
        {
            UserId = userId,
            NoteId = noteId,
            FileName = safeName,
            ContentType = SafeType(contentType, extension),
            Size = size,
            Kind = KindOf(extension)
        };

        var path = PathFor(userId, file.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using (var output = File.Create(path))
        {
            await content.CopyToAsync(output, ct);
        }

        db.NoteFiles.Add(file);
        var note = await db.Notes.FirstAsync(n => n.Id == noteId, ct);
        note.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(file);
    }

    public async Task<NoteFileOpen?> OpenAsync(string userId, Guid fileId, CancellationToken ct = default)
    {
        var file = await db.NoteFiles.AsNoTracking().FirstOrDefaultAsync(f => f.UserId == userId && f.Id == fileId, ct);
        if (file is null)
        {
            return null;
        }

        var path = PathFor(userId, file.Id);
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

        db.NoteFiles.Remove(file);
        await db.SaveChangesAsync(ct);
        TryDelete(PathFor(userId, file.Id));
        return true;
    }

    public async Task DeleteForNoteAsync(string userId, Guid noteId, CancellationToken ct = default)
    {
        var files = await db.NoteFiles.Where(f => f.UserId == userId && f.NoteId == noteId).ToListAsync(ct);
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
        ".mp4" or ".webm" or ".ogg" or ".ogv" or ".mov" or ".m4v" => "video",
        ".pdf" => "pdf",
        ".xlsx" or ".xls" => "sheet",
        ".csv" => "csv",
        ".xml" => "xml",
        ".txt" or ".md" or ".json" => "text",
        _ => "file"
    };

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
        var mapped = extension.ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".mp4" or ".m4v" => "video/mp4",
            ".webm" => "video/webm",
            ".ogg" or ".ogv" => "video/ogg",
            ".mov" => "video/quicktime",
            ".pdf" => "application/pdf",
            ".csv" => "text/csv",
            ".xml" => "application/xml",
            ".txt" or ".md" => "text/plain",
            ".json" => "application/json",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ".xls" => "application/vnd.ms-excel",
            _ => "application/octet-stream"
        };

        if (mapped != "application/octet-stream")
        {
            return mapped;
        }

        if (!string.IsNullOrWhiteSpace(contentType) && contentType.Length <= 120 && !contentType.Contains('\n'))
        {
            return contentType;
        }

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
