using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Application.Validation;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Validation;

namespace NoteValut.Infrastructure.Services;

public sealed class DiagramService(NoteValutDbContext db, RequestGuard validation) : IDiagramService
{
    public async Task<IReadOnlyList<DiagramListItemDto>> ListAsync(string userId, DiagramQuery query, CancellationToken ct = default)
    {
        var limit = Math.Clamp(query.Limit, 1, 80);
        validation.Check(query);
        var term = PlannerRules.NormalizeSearch(query.Search);

        var diagrams = await db.Diagrams.AsNoTracking().Where(d => d.UserId == userId).ToListAsync(ct);
        if (term is not null)
        {
            diagrams = diagrams.Where(d => d.Title.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return diagrams
            .OrderByDescending(d => d.UpdatedAt)
            .Take(limit)
            .Select(MapList)
            .ToList();
    }

    public async Task<PagedResult<DiagramListItemDto>> ListPagedAsync(string userId, DiagramQuery query, CancellationToken ct = default)
    {
        validation.Check(query);
        var size = Math.Clamp(query.PageSize, 1, 80);
        var term = PlannerRules.NormalizeSearch(query.Search);

        var diagrams = await db.Diagrams.AsNoTracking().Where(d => d.UserId == userId).ToListAsync(ct);
        if (term is not null)
        {
            diagrams = diagrams.Where(d => d.Title.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var ordered = diagrams.OrderByDescending(d => d.UpdatedAt).ToList();
        var total = ordered.Count;
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)size));
        var page = Math.Clamp(query.Page, 1, pages);
        return new PagedResult<DiagramListItemDto>
        {
            Items = ordered.Skip((page - 1) * size).Take(size).Select(MapList).ToList(),
            Page = page,
            PageSize = size,
            TotalCount = total
        };
    }

    public async Task<DiagramDto?> GetAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var diagram = await db.Diagrams.AsNoTracking().FirstOrDefaultAsync(d => d.UserId == userId && d.Id == id, ct);
        return diagram is null ? null : Map(diagram);
    }

    public async Task<DiagramDto> CreateAsync(string userId, CreateDiagramRequest request, CancellationToken ct = default)
    {
        validation.Check(request);
        var titleErrors = new List<string>();
        var title = DiagramRules.Title(request.Title, titleErrors);
        PlannerRules.Ensure(titleErrors);

        var diagram = new Diagram
        {
            UserId = userId,
            Title = title,
            Graph = DiagramRules.GraphFor(request.Template)
        };
        db.Diagrams.Add(diagram);
        await db.SaveChangesAsync(ct);
        return Map(diagram);
    }

    public async Task<DiagramDto?> SaveAsync(string userId, Guid id, SaveDiagramRequest request, CancellationToken ct = default)
    {
        var diagram = await db.Diagrams.FirstOrDefaultAsync(d => d.UserId == userId && d.Id == id, ct);
        if (diagram is null)
        {
            return null;
        }

        validation.Check(request);
        var errors = new List<string>();
        diagram.Title = DiagramRules.Title(request.Title, errors);
        diagram.Graph = DiagramRules.Graph(request.Graph, errors);
        PlannerRules.Ensure(errors);
        diagram.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(diagram);
    }

    public async Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var diagram = await db.Diagrams.FirstOrDefaultAsync(d => d.UserId == userId && d.Id == id, ct);
        if (diagram is null)
        {
            return false;
        }

        db.Diagrams.Remove(diagram);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static DiagramDto Map(Diagram diagram) => new(diagram.Id, diagram.Title, diagram.Graph, diagram.UpdatedAt);

    private static DiagramListItemDto MapList(Diagram diagram)
    {
        var (nodes, edges) = DiagramRules.Counts(diagram.Graph);
        return new DiagramListItemDto(diagram.Id, diagram.Title, diagram.UpdatedAt, nodes, edges, DiagramRules.Preview(diagram.Graph));
    }
}
