using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Application.Validation;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Validation;

namespace NoteValut.Infrastructure.Services;

public sealed class DatabaseService(NoteValutDbContext db, RequestGuard validation) : IDatabaseService
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public async Task<IReadOnlyList<DatabaseListItemDto>> ListAsync(string userId, CancellationToken ct = default)
    {
        var items = await db.Databases.AsNoTracking()
            .Where(item => item.UserId == userId)
            .Select(item => new DatabaseListItemDto(item.Id, item.Title, item.View, item.Rows.Count, item.UpdatedAt))
            .ToListAsync(ct);
        return items
            .OrderByDescending(item => item.UpdatedAt)
            .ThenBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<DatabaseDto?> GetAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var item = await LoadAsync(userId, id, tracking: false, ct);
        return item is null ? null : Map(item);
    }

    public async Task<DatabaseDto> CreateAsync(string userId, CreateDatabaseRequest request, CancellationToken ct = default)
    {
        validation.Check(request);
        var count = await db.Databases.CountAsync(item => item.UserId == userId, ct);
        if (count >= PlannerRules.DatabaseCountMax)
        {
            throw new ValidationException($"You can keep at most {PlannerRules.DatabaseCountMax} databases.");
        }

        var database = new VaultDatabase
        {
            UserId = userId,
            Title = DatabaseRules.RequireTitle(request.Title),
            View = "table"
        };
        db.Databases.Add(database);
        db.DatabaseProperties.Add(new DatabaseProperty
        {
            DatabaseId = database.Id,
            Name = "Status",
            Kind = "select",
            Options = "Todo|Doing|Done",
            SortOrder = 0
        });
        db.DatabaseProperties.Add(new DatabaseProperty
        {
            DatabaseId = database.Id,
            Name = "Date",
            Kind = "date",
            SortOrder = 1
        });
        await db.SaveChangesAsync(ct);
        return (await GetAsync(userId, database.Id, ct))!;
    }

    public async Task<DatabaseDto?> SaveAsync(string userId, Guid id, SaveDatabaseRequest request, CancellationToken ct = default)
    {
        validation.Check(request);
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        item.Title = DatabaseRules.RequireTitle(request.Title);
        item.View = DatabaseRules.NormalizeView(request.View);
        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<bool> DeleteAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var item = await db.Databases.FirstOrDefaultAsync(row => row.UserId == userId && row.Id == id, ct);
        if (item is null)
        {
            return false;
        }

        item.DeletedAt = DateTimeOffset.UtcNow;
        item.UpdatedAt = item.DeletedAt.Value;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<DatabaseDto?> AddPropertyAsync(string userId, Guid id, SaveDatabasePropertyRequest request, CancellationToken ct = default)
    {
        validation.Check(request);
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        if (item.Properties.Count >= PlannerRules.DatabasePropertyMax)
        {
            throw new ValidationException($"A database can have at most {PlannerRules.DatabasePropertyMax} properties.");
        }

        var name = request.Name.Trim();
        if (item.Properties.Any(property => string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ValidationException("That property name is already used.");
        }

        var kind = DatabaseRules.NormalizeKind(request.Kind);
        db.DatabaseProperties.Add(new DatabaseProperty
        {
            DatabaseId = item.Id,
            Name = name,
            Kind = kind,
            Options = kind == "select" ? JoinOptions(request.Options) : null,
            SortOrder = item.Properties.Count == 0 ? 0 : item.Properties.Max(property => property.SortOrder) + 1
        });
        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<DatabaseDto?> RemovePropertyAsync(string userId, Guid id, Guid propertyId, CancellationToken ct = default)
    {
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        var property = item.Properties.FirstOrDefault(row => row.Id == propertyId);
        if (property is null)
        {
            throw new ValidationException("That property is gone.");
        }

        db.DatabaseProperties.Remove(property);
        foreach (var row in item.Rows)
        {
            var values = ReadValues(row.ValuesJson);
            values.Remove(property.Name);
            row.ValuesJson = WriteValues(values);
            row.UpdatedAt = DateTimeOffset.UtcNow;
        }

        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<DatabaseDto?> AddRowAsync(string userId, Guid id, SaveDatabaseRowRequest request, CancellationToken ct = default)
    {
        validation.Check(request);
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        if (item.Rows.Count >= PlannerRules.DatabaseRowMax)
        {
            throw new ValidationException($"A database can have at most {PlannerRules.DatabaseRowMax} rows.");
        }

        db.DatabaseRows.Add(new DatabaseRow
        {
            DatabaseId = item.Id,
            Title = request.Title.Trim(),
            ValuesJson = WriteValues(CleanValues(item, request.Values)),
            SortOrder = item.Rows.Count == 0 ? 0 : item.Rows.Max(row => row.SortOrder) + 1
        });
        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<DatabaseDto?> SaveRowAsync(string userId, Guid id, Guid rowId, SaveDatabaseRowRequest request, CancellationToken ct = default)
    {
        validation.Check(request);
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        var row = item.Rows.FirstOrDefault(candidate => candidate.Id == rowId);
        if (row is null)
        {
            throw new ValidationException("That row is gone.");
        }

        row.Title = request.Title.Trim();
        row.ValuesJson = WriteValues(CleanValues(item, request.Values));
        row.UpdatedAt = DateTimeOffset.UtcNow;
        item.UpdatedAt = row.UpdatedAt;
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<DatabaseDto?> DeleteRowAsync(string userId, Guid id, Guid rowId, CancellationToken ct = default)
    {
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        var row = item.Rows.FirstOrDefault(candidate => candidate.Id == rowId);
        if (row is null)
        {
            return await GetAsync(userId, id, ct);
        }

        db.DatabaseRows.Remove(row);
        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    private async Task<VaultDatabase?> LoadAsync(string userId, Guid id, bool tracking, CancellationToken ct)
    {
        var query = tracking ? db.Databases.AsQueryable() : db.Databases.AsNoTracking();
        return await query
            .Include(item => item.Properties)
            .Include(item => item.Rows)
            .FirstOrDefaultAsync(item => item.UserId == userId && item.Id == id, ct);
    }

    private static DatabaseDto Map(VaultDatabase item) => new(
        item.Id,
        item.Title,
        item.View,
        item.UpdatedAt,
        item.Properties.OrderBy(property => property.SortOrder).Select(property => new DatabasePropertyDto(
            property.Id,
            property.Name,
            property.Kind,
            SplitOptions(property.Options),
            property.SortOrder)).ToList(),
        item.Rows.OrderBy(row => row.SortOrder).Select(row => new DatabaseRowDto(
            row.Id,
            row.Title,
            ReadValues(row.ValuesJson),
            row.SortOrder)).ToList());

    private static Dictionary<string, string> CleanValues(VaultDatabase item, IReadOnlyDictionary<string, string>? values)
    {
        var clean = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (values is null)
        {
            return clean;
        }

        foreach (var property in item.Properties)
        {
            if (!values.TryGetValue(property.Name, out var raw) && !values.TryGetValue(property.Id.ToString(), out raw))
            {
                continue;
            }

            var value = raw?.Trim() ?? "";
            if (value.Length == 0)
            {
                continue;
            }

            if (value.Length > PlannerRules.DatabaseValueMax)
            {
                throw new ValidationException($"A value can be at most {PlannerRules.DatabaseValueMax} characters.");
            }

            if (property.Kind == "select")
            {
                var options = SplitOptions(property.Options);
                if (options.Count > 0 && !options.Contains(value, StringComparer.OrdinalIgnoreCase))
                {
                    throw new ValidationException("Choose one of the listed options.");
                }
            }
            else if (property.Kind == "date" && !DateOnly.TryParse(value, out _))
            {
                throw new ValidationException("Enter a valid date.");
            }
            else if (property.Kind == "number" && !decimal.TryParse(value, out _))
            {
                throw new ValidationException("Enter a valid number.");
            }
            else if (property.Kind == "checkbox")
            {
                value = value is "true" or "1" or "yes" or "on" ? "true" : "false";
            }

            clean[property.Name] = value;
        }

        return clean;
    }

    private static Dictionary<string, string> ReadValues(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json, Json)
                ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static string WriteValues(Dictionary<string, string> values) => JsonSerializer.Serialize(values);

    private static string JoinOptions(IReadOnlyList<string>? options)
    {
        var clean = (options ?? [])
            .Select(option => option.Trim())
            .Where(option => option.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(12)
            .ToList();
        return clean.Count == 0 ? "Todo|Doing|Done" : string.Join('|', clean);
    }

    private static IReadOnlyList<string> SplitOptions(string? options) =>
        string.IsNullOrWhiteSpace(options)
            ? []
            : options.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
