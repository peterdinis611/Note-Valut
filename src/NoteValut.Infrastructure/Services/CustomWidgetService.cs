using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Application.Validation;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Validation;

namespace NoteValut.Infrastructure.Services;

public sealed class CustomWidgetService(NoteValutDbContext db, RequestGuard validation) : ICustomWidgetService
{
    public async Task<IReadOnlyList<CustomWidgetDto>> ListAsync(string userId, CancellationToken ct = default)
    {
        var widgets = await db.CustomWidgets.AsNoTracking()
            .Where(w => w.UserId == userId)
            .ToListAsync(ct);
        return widgets
            .OrderByDescending(w => w.UpdatedAt)
            .Select(Map)
            .ToList();
    }

    public async Task<CustomWidgetDto?> GetAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var widget = await db.CustomWidgets.AsNoTracking().FirstOrDefaultAsync(w => w.UserId == userId && w.Id == id, ct);
        return widget is null ? null : Map(widget);
    }

    public async Task<CustomWidgetDto> CreateAsync(string userId, CancellationToken ct = default)
    {
        var count = await db.CustomWidgets.CountAsync(w => w.UserId == userId, ct);
        if (count >= WidgetRules.CountMax)
        {
            throw new ValidationException("You can keep at most 8 custom widgets.");
        }

        var widget = new CustomWidget
        {
            UserId = userId,
            Name = "Custom widget",
            Source = WidgetRules.StarterSource,
            Enabled = true,
            Compiled = false
        };
        db.CustomWidgets.Add(widget);
        await db.SaveChangesAsync(ct);
        return Map(widget);
    }

    public async Task<CustomWidgetDto?> SaveAsync(string userId, Guid id, SaveCustomWidgetRequest request, CancellationToken ct = default)
    {
        var widget = await db.CustomWidgets.FirstOrDefaultAsync(w => w.UserId == userId && w.Id == id, ct);
        if (widget is null)
        {
            return null;
        }

        validation.Check(request);
        var errors = new List<string>();
        var name = WidgetRules.Name(request.Name, errors);
        var source = WidgetRules.Source(request.Source, errors);
        var replaces = WidgetRules.Replaces(request.Replaces, errors);
        PlannerRules.Ensure(errors);

        if (replaces is not null)
        {
            var taken = await db.CustomWidgets.AnyAsync(
                w => w.UserId == userId && w.Id != id && w.Enabled && w.Replaces == replaces,
                ct);
            if (taken && request.Enabled)
            {
                throw new ValidationException("Another widget already replaces that dashboard widget.");
            }
        }

        widget.Name = name;
        widget.Source = source;
        widget.Replaces = replaces;
        widget.Enabled = request.Enabled;
        widget.Compiled = request.Compiled;
        widget.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(widget);
    }

    public async Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var widget = await db.CustomWidgets.FirstOrDefaultAsync(w => w.UserId == userId && w.Id == id, ct);
        if (widget is null)
        {
            return false;
        }

        db.CustomWidgets.Remove(widget);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static CustomWidgetDto Map(CustomWidget widget) =>
        new(widget.Id, widget.Name, widget.Source, widget.Replaces, widget.Enabled, widget.Compiled, widget.UpdatedAt);
}
