using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;

namespace NoteValut.Infrastructure.Services;

public sealed class VaultFileService(NoteValutDbContext db, IHostEnvironment env, IContentShareService shares) : IVaultFileService
{
    public const long MaxBytes = 12 * 1024 * 1024;

    private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".webp",
        ".pdf", ".xlsx", ".xls", ".csv", ".xml", ".txt", ".md", ".json",
        ".zip", ".docx"
    };

    public async Task<VaultFileDto> AddAsync(string userId, string fileName, string? contentType, Stream content, long size, CancellationToken ct = default)
    {
        var safeName = Path.GetFileName(fileName ?? "").Trim();
        if (string.IsNullOrWhiteSpace(safeName))
        {
            throw new ValidationException("The file needs a name.");
        }

        if (safeName.Length > 180)
        {
            safeName = safeName[..180];
        }

        var extension = Path.GetExtension(safeName);
        if (string.IsNullOrWhiteSpace(extension) || !Allowed.Contains(extension))
        {
            throw new ValidationException("That file type cannot be attached.");
        }

        if (size <= 0 || size > MaxBytes)
        {
            throw new ValidationException("A file can be at most 12 MB.");
        }

        await using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        if (buffer.Length <= 0 || buffer.Length > MaxBytes)
        {
            throw new ValidationException("A file can be at most 12 MB.");
        }

        var file = new VaultFile
        {
            UserId = userId,
            FileName = safeName,
            ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType.Trim(),
            Size = buffer.Length
        };

        var path = PathFor(userId, file.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        buffer.Position = 0;
        await using (var output = File.Create(path))
        {
            await buffer.CopyToAsync(output, ct);
        }

        db.VaultFiles.Add(file);
        await db.SaveChangesAsync(ct);
        return new VaultFileDto(file.Id, file.FileName, file.ContentType, file.Size, file.CreatedAt);
    }

    public async Task<VaultFileOpen?> OpenAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var file = await db.VaultFiles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, ct);
        if (file is null || (file.UserId != userId && !await shares.CanOpenVaultFileAsync(userId, id, ct)))
        {
            return null;
        }

        var path = PathFor(file.UserId, file.Id);
        if (!File.Exists(path))
        {
            return null;
        }

        return new VaultFileOpen
        {
            File = new VaultFileDto(file.Id, file.FileName, file.ContentType, file.Size, file.CreatedAt),
            Content = File.OpenRead(path)
        };
    }

    private string PathFor(string userId, Guid fileId)
    {
        var safeUser = string.Concat(userId.Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_'));
        return Path.Combine(env.ContentRootPath, "App_Data", "files", safeUser, "db-" + fileId.ToString("N"));
    }
}
