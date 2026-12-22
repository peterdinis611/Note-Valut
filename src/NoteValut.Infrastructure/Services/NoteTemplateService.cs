using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Application.Validation;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Validation;

namespace NoteValut.Infrastructure.Services;

public sealed class NoteTemplateService(
    NoteValutDbContext db,
    INoteService notes,
    RequestGuard validation) : INoteTemplateService
{
    public async Task<IReadOnlyList<TemplateListItemDto>> ListAsync(string userId, TemplateQuery query, CancellationToken ct = default)
    {
        validation.Check(query);
        var limit = Math.Clamp(query.Limit, 1, 80);
        var term = PlannerRules.NormalizeSearch(query.Search);
        var language = query.Language;

        var presets = TemplateCatalog.All(language)
            .Select(TemplateCatalog.ToListItem)
            .Where(item => Matches(item.Title, item.Summary, item.Preview, term))
            .ToList();

        var custom = await db.NoteTemplates.AsNoTracking()
            .Where(t => t.UserId == userId)
            .ToListAsync(ct);

        var mine = custom
            .Where(t => Matches(t.Title, t.Summary, NoteHtml.Preview(t.Content), term))
            .OrderByDescending(t => t.UpdatedAt)
            .Select(MapList)
            .ToList();

        return presets.Concat(mine).Take(limit).ToList();
    }

    public async Task<TemplateDto?> GetAsync(string userId, Guid id, string? language = null, CancellationToken ct = default)
    {
        var preset = TemplateCatalog.All(language).FirstOrDefault(item => item.Id == id);
        if (preset is not null)
        {
            return TemplateCatalog.ToDto(preset);
        }

        var template = await db.NoteTemplates.AsNoTracking()
            .FirstOrDefaultAsync(t => t.UserId == userId && t.Id == id, ct);
        return template is null ? null : Map(template);
    }

    public async Task<TemplateDto> CreateAsync(string userId, CreateTemplateRequest request, CancellationToken ct = default)
    {
        validation.Check(request);
        var count = await db.NoteTemplates.CountAsync(t => t.UserId == userId, ct);
        if (count >= PlannerRules.TemplateCountMax)
        {
            throw new ValidationException($"You can keep at most {PlannerRules.TemplateCountMax} templates.");
        }

        var preset = TemplateCatalog.Find(request.FromPreset, request.Language);
        var title = PlannerRules.NoteTitle(string.IsNullOrWhiteSpace(request.Title) ? preset?.Title : request.Title);
        var summary = string.IsNullOrWhiteSpace(request.Summary) ? preset?.Summary : request.Summary.Trim();
        var category = TemplateCatalog.NormalizeCategory(request.Category ?? preset?.Category);
        var content = request.Content ?? preset?.Content ?? "<p></p>";

        var template = new NoteTemplate
        {
            UserId = userId,
            Title = title,
            Summary = summary,
            Category = category,
            Content = NoteHtmlSanitizer.Clean(content)
        };
        db.NoteTemplates.Add(template);
        await db.SaveChangesAsync(ct);
        return Map(template);
    }

    public async Task<TemplateDto?> SaveAsync(string userId, Guid id, SaveTemplateRequest request, CancellationToken ct = default)
    {
        if (TemplateCatalog.All(null).Any(item => item.Id == id))
        {
            throw new ValidationException("Built-in templates stay as they are. Copy one to edit it.");
        }

        var template = await db.NoteTemplates.FirstOrDefaultAsync(t => t.UserId == userId && t.Id == id, ct);
        if (template is null)
        {
            return null;
        }

        validation.Check(request);
        template.Title = PlannerRules.NoteTitle(request.Title);
        template.Summary = string.IsNullOrWhiteSpace(request.Summary) ? null : request.Summary.Trim();
        template.Category = TemplateCatalog.NormalizeCategory(request.Category);
        template.Content = NoteHtmlSanitizer.Clean(request.Content);
        template.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(template);
    }

    public async Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default)
    {
        if (TemplateCatalog.All(null).Any(item => item.Id == id))
        {
            throw new ValidationException("Built-in templates stay in the vault.");
        }

        var template = await db.NoteTemplates.FirstOrDefaultAsync(t => t.UserId == userId && t.Id == id, ct);
        if (template is null)
        {
            return false;
        }

        db.NoteTemplates.Remove(template);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<NoteDto> ApplyAsync(string userId, Guid id, string? language = null, CancellationToken ct = default)
    {
        var template = await GetAsync(userId, id, language, ct)
            ?? throw new ValidationException("That template is gone.");

        var created = await notes.CreateAsync(userId, new CreateNoteRequest(template.Title, null), ct);
        var saved = await notes.SaveAsync(userId, created.Id, new SaveNoteRequest(template.Title, null, [], template.Content), ct);
        return saved ?? created;
    }

    private static bool Matches(string title, string? summary, string? preview, string? term)
    {
        if (term is null)
        {
            return true;
        }

        return title.Contains(term, StringComparison.OrdinalIgnoreCase)
               || (summary?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)
               || (preview?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    private static TemplateDto Map(NoteTemplate template) =>
        new(template.Id, template.Title, template.Summary, template.Category, template.Content, template.UpdatedAt, false, null);

    private static TemplateListItemDto MapList(NoteTemplate template) =>
        new(template.Id, template.Title, template.Summary, template.Category, NoteHtml.Preview(template.Content), false, null, template.UpdatedAt);
}
