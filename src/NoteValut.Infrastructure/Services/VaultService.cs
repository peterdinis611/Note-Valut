using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Dtos;
using NoteValut.Domain.Enums;
using NoteValut.Infrastructure.Data;

namespace NoteValut.Infrastructure.Services;

public sealed class VaultService(NoteValutDbContext db) : IVaultService
{
    public async Task<VaultSummaryDto> GetSummaryAsync(string userId, CancellationToken ct = default)
    {
        var notes = await db.Notes.CountAsync(n => n.UserId == userId, ct);
        var tasks = await db.Tasks.CountAsync(t => t.UserId == userId, ct);
        var openTasks = await db.Tasks.CountAsync(t => t.UserId == userId && t.Status != WorkStatus.Done, ct);
        var events = await db.Events.CountAsync(e => e.UserId == userId, ct);
        var folders = await db.Folders.CountAsync(f => f.UserId == userId, ct);
        var tags = await db.Tags.CountAsync(t => t.UserId == userId, ct);
        var habits = await db.Habits.CountAsync(h => h.UserId == userId, ct);
        var files = await db.NoteFiles.CountAsync(f => f.Note != null && f.Note.UserId == userId, ct);
        var diagrams = await db.Diagrams.CountAsync(d => d.UserId == userId, ct);

        return new VaultSummaryDto(notes, tasks, openTasks, events, folders, tags, habits, files, diagrams);
    }
}
