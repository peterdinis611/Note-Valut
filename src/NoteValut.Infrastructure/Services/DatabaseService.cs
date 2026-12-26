using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Application.Validation;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;
using NoteValut.Infrastructure.Identity;
using NoteValut.Infrastructure.Validation;

namespace NoteValut.Infrastructure.Services;

public sealed partial class DatabaseService(
    NoteValutDbContext db,
    RequestGuard validation,
    UserManager<ApplicationUser> users,
    IInboxService inbox) : IDatabaseService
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
        return item is null ? null : await MapAsync(userId, item, userId, ct);
    }

    public async Task<DatabaseDto?> GetAsync(string userId, Guid id, string viewerId, CancellationToken ct = default)
    {
        var item = await LoadAsync(userId, id, tracking: false, ct);
        return item is null ? null : await MapAsync(userId, item, string.IsNullOrWhiteSpace(viewerId) ? userId : viewerId, ct);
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
            Kind = "status",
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
            Options = await OptionsForAsync(userId, item.Id, kind, request.Options, ct),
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

        var values = CleanValues(item, request.Values);
        await EnsureLinksAsync(userId, item, values, ct);
        var content = "<p></p>";
        var title = request.Title.Trim();
        if (request.TemplateId is Guid templateId)
        {
            var template = await db.DatabaseRowTemplates.FirstOrDefaultAsync(
                row => row.DatabaseId == item.Id && row.Id == templateId, ct);
            if (template is null)
            {
                throw new ValidationException("That row template is gone.");
            }

            title = string.IsNullOrWhiteSpace(title) ? template.Title : title;
            var seeded = ReadValues(template.ValuesJson);
            foreach (var pair in values)
            {
                seeded[pair.Key] = pair.Value;
            }

            values = CleanValues(item, seeded);
            content = NoteHtmlSanitizer.Clean(template.Content);
        }
        else if (!string.IsNullOrWhiteSpace(request.Content))
        {
            content = NoteHtmlSanitizer.Clean(request.Content);
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ValidationException("A row needs a name.");
        }

        var row = new DatabaseRow
        {
            DatabaseId = item.Id,
            Title = title,
            ValuesJson = WriteValues(values),
            Content = content,
            SortOrder = item.Rows.Count == 0 ? 0 : item.Rows.Max(candidate => candidate.SortOrder) + 1
        };
        db.DatabaseRows.Add(row);
        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        await ApplyAutomationsAsync(userId, item, row, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), values, ct);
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

        var before = ReadValues(row.ValuesJson);
        var values = CleanValues(item, request.Values);
        await EnsureLinksAsync(userId, item, values, ct);
        row.Title = request.Title.Trim();
        row.ValuesJson = WriteValues(values);
        if (request.Content is not null)
        {
            row.Content = NoteHtmlSanitizer.Clean(request.Content);
        }

        row.UpdatedAt = DateTimeOffset.UtcNow;
        item.UpdatedAt = row.UpdatedAt;
        await db.SaveChangesAsync(ct);
        await ApplyAutomationsAsync(userId, item, row, before, values, ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<DatabaseDto?> SaveViewAsync(string userId, Guid id, SaveDatabaseViewRequest request, CancellationToken ct = default)
    {
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        var filter = request.Filter?.Trim();
        item.Filter = string.IsNullOrWhiteSpace(filter) ? null : filter.Length <= 120 ? filter : filter[..120];
        var sort = request.SortKey?.Trim();
        item.SortKey = string.IsNullOrWhiteSpace(sort) ? null : sort.Length <= 40 ? sort : sort[..40];
        item.SortDesc = request.SortDesc;
        item.UpdatedAt = DateTimeOffset.UtcNow;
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

    public async Task<SqlImportResultDto> ImportSqlAsync(string userId, string script, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(script))
        {
            throw new ValidationException("Choose a SQL script.");
        }

        var dump = SqlDump.Parse(script);
        if (dump.Tables.Count == 0)
        {
            throw new ValidationException("The SQL script has no tables.");
        }

        var existing = await db.Databases.CountAsync(item => item.UserId == userId, ct);
        if (existing + dump.Tables.Count > PlannerRules.DatabaseCountMax)
        {
            throw new ValidationException($"You can keep at most {PlannerRules.DatabaseCountMax} databases.");
        }

        var usedTitles = (await db.Databases.AsNoTracking()
                .Where(item => item.UserId == userId)
                .Select(item => item.Title)
                .ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var warnings = dump.Warnings.Distinct(StringComparer.Ordinal).ToList();
        var created = new Dictionary<string, VaultDatabase>(StringComparer.OrdinalIgnoreCase);
        var props = new Dictionary<string, List<DatabaseProperty>>(StringComparer.OrdinalIgnoreCase);
        var stored = new Dictionary<string, List<DatabaseRow>>(StringComparer.OrdinalIgnoreCase);
        var keys = new Dictionary<string, Dictionary<string, Guid>>(StringComparer.OrdinalIgnoreCase);
        var rowCount = 0;
        var relationCount = 0;

        foreach (var table in dump.Tables)
        {
            var database = new VaultDatabase
            {
                UserId = userId,
                Title = UniqueTitle(table.Name, usedTitles),
                View = "table"
            };
            db.Databases.Add(database);
            created[table.Name] = database;
            props[table.Name] = [];
            stored[table.Name] = [];
            keys[table.Name] = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);

            var columns = table.Columns.Take(PlannerRules.DatabasePropertyMax).ToList();
            if (table.Columns.Count > columns.Count)
            {
                warnings.Add("Some columns were skipped because a database can have at most 24 properties.");
            }

            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sort = 0;
            foreach (var column in columns)
            {
                var name = UniqueName(column.Name, usedNames);
                var property = new DatabaseProperty
                {
                    DatabaseId = database.Id,
                    Name = name,
                    Kind = column.Kind == "select" && column.Options.Count == 0 ? "text" : column.Kind,
                    Options = column.Kind == "select" && column.Options.Count > 0 ? string.Join('|', column.Options) : null,
                    SortOrder = sort++
                };
                db.DatabaseProperties.Add(property);
                props[table.Name].Add(property);
            }

            var titleColumn = TitleColumn(table, columns);
            var titleName = titleColumn is null
                ? null
                : props[table.Name].First(item => item.SortOrder == columns.FindIndex(column => string.Equals(column.Name, titleColumn.Name, StringComparison.OrdinalIgnoreCase))).Name;
            var pkColumn = columns.FirstOrDefault(column =>
                string.Equals(column.Name, table.PrimaryKey, StringComparison.OrdinalIgnoreCase));
            var pkName = pkColumn is null
                ? null
                : props[table.Name].First(item => item.SortOrder == columns.FindIndex(column => string.Equals(column.Name, pkColumn.Name, StringComparison.OrdinalIgnoreCase))).Name;
            var take = table.Rows.Take(PlannerRules.DatabaseRowMax).ToList();
            if (table.Rows.Count > take.Count)
            {
                warnings.Add("Some rows were skipped because a table can have at most 200 rows.");
            }

            var rowSort = 0;
            foreach (var raw in take)
            {
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (var index = 0; index < columns.Count; index++)
                {
                    var column = columns[index];
                    var property = props[table.Name].First(item => item.SortOrder == index);
                    var sourceIndex = table.Columns.FindIndex(item => string.Equals(item.Name, column.Name, StringComparison.OrdinalIgnoreCase));
                    var cell = sourceIndex >= 0 && sourceIndex < raw.Length ? raw[sourceIndex] : null;
                    var normalized = SqlDump.NormalizeValue(property.Kind, cell);
                    if (normalized is null)
                    {
                        continue;
                    }

                    if (property.Kind == "select")
                    {
                        var options = SplitOptions(property.Options);
                        if (options.Count > 0 && !options.Contains(normalized, StringComparer.OrdinalIgnoreCase))
                        {
                            normalized = options[0];
                        }
                    }

                    values[property.Name] = normalized;
                }

                var title = RowTitle(values, titleName, pkName, rowSort + 1);
                var row = new DatabaseRow
                {
                    DatabaseId = database.Id,
                    Title = title,
                    ValuesJson = WriteValues(values),
                    SortOrder = rowSort++
                };
                db.DatabaseRows.Add(row);
                stored[table.Name].Add(row);
                rowCount++;

                if (pkColumn is not null)
                {
                    var pkIndex = table.Columns.FindIndex(item => string.Equals(item.Name, pkColumn.Name, StringComparison.OrdinalIgnoreCase));
                    var pkValue = pkIndex >= 0 && pkIndex < raw.Length ? raw[pkIndex] : null;
                    if (!string.IsNullOrWhiteSpace(pkValue))
                    {
                        keys[table.Name][pkValue.Trim()] = row.Id;
                    }
                }
            }

        }

        foreach (var table in dump.Tables)
        {
            if (!created.TryGetValue(table.Name, out var database))
            {
                continue;
            }

            foreach (var foreign in table.ForeignKeys)
            {
                if (!created.TryGetValue(foreign.TargetTable, out var target))
                {
                    continue;
                }

                if (target.Id == database.Id)
                {
                    warnings.Add("A self-link stayed as a plain value.");
                    continue;
                }

                var property = props[table.Name].FirstOrDefault(item =>
                    string.Equals(item.Name, foreign.Column, StringComparison.OrdinalIgnoreCase)
                    || item.Name.StartsWith(foreign.Column, StringComparison.OrdinalIgnoreCase));
                if (property is null)
                {
                    if (props[table.Name].Count >= PlannerRules.DatabasePropertyMax)
                    {
                        continue;
                    }

                    property = new DatabaseProperty
                    {
                        DatabaseId = database.Id,
                        Name = UniqueName(foreign.Column, props[table.Name].Select(item => item.Name).ToHashSet(StringComparer.OrdinalIgnoreCase)),
                        Kind = "relation",
                        Options = target.Id.ToString("D"),
                        SortOrder = props[table.Name].Count == 0 ? 0 : props[table.Name].Max(item => item.SortOrder) + 1
                    };
                    db.DatabaseProperties.Add(property);
                    props[table.Name].Add(property);
                }
                else
                {
                    property.Kind = "relation";
                    property.Options = target.Id.ToString("D");
                }

                var targetKeys = keys.GetValueOrDefault(foreign.TargetTable) ?? [];
                foreach (var row in stored[table.Name])
                {
                    var values = ReadValues(row.ValuesJson);
                    if (!values.TryGetValue(property.Name, out var raw) || string.IsNullOrWhiteSpace(raw))
                    {
                        continue;
                    }

                    if (Guid.TryParse(raw, out _))
                    {
                        continue;
                    }

                    if (targetKeys.TryGetValue(raw.Trim(), out var linked))
                    {
                        values[property.Name] = linked.ToString("D");
                        row.ValuesJson = WriteValues(values);
                    }
                    else
                    {
                        values.Remove(property.Name);
                        row.ValuesJson = WriteValues(values);
                    }
                }

                relationCount++;
            }
        }

        await db.SaveChangesAsync(ct);
        var list = dump.Tables
            .Select(table =>
            {
                var item = created[table.Name];
                return new DatabaseListItemDto(item.Id, item.Title, item.View, stored[table.Name].Count, item.UpdatedAt);
            })
            .ToList();
        return new SqlImportResultDto(list, list.Count, rowCount, relationCount, warnings.Distinct(StringComparer.Ordinal).ToList());
    }

    public async Task<DatabaseSchemaDto> SchemaAsync(string userId, CancellationToken ct = default)
    {
        var items = await db.Databases.AsNoTracking()
            .Include(item => item.Properties)
            .Include(item => item.Rows)
            .Where(item => item.UserId == userId)
            .ToListAsync(ct);
        var titles = items.ToDictionary(item => item.Id, item => item.Title);
        var tables = items
            .OrderBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(item => new DatabaseSchemaTableDto(
                item.Id,
                item.Title,
                item.Rows.Count,
                item.Properties.OrderBy(property => property.SortOrder).Select(property =>
                {
                    Guid? target = property.Kind == "relation" && Guid.TryParse(property.Options, out var id) ? id : null;
                    return new DatabaseSchemaColumnDto(
                        property.Name,
                        property.Kind,
                        target,
                        target is Guid linked && titles.TryGetValue(linked, out var title) ? title : null);
                }).ToList()))
            .ToList();
        var links = new List<DatabaseSchemaLinkDto>();
        foreach (var table in tables)
        {
            foreach (var column in table.Columns.Where(column => column.Kind == "relation" && column.TargetDatabaseId is not null))
            {
                links.Add(new DatabaseSchemaLinkDto(
                    table.Id,
                    table.Title,
                    column.Name,
                    column.TargetDatabaseId!.Value,
                    column.TargetTitle ?? ""));
            }
        }

        return new DatabaseSchemaDto(tables, links);
    }

    private async Task<VaultDatabase?> LoadAsync(string userId, Guid id, bool tracking, CancellationToken ct)
    {
        var query = tracking ? db.Databases.AsQueryable() : db.Databases.AsNoTracking();
        return await query
            .Include(item => item.Properties)
            .Include(item => item.Rows)
            .Include(item => item.SavedViews)
            .Include(item => item.Templates)
            .FirstOrDefaultAsync(item => item.UserId == userId && item.Id == id, ct);
    }

    private async Task<DatabaseDto> MapAsync(string userId, VaultDatabase item, string viewerId, CancellationToken ct)
    {
        var properties = item.Properties.OrderBy(property => property.SortOrder).Select(MapProperty).ToList();
        var rows = item.Rows.OrderBy(row => row.SortOrder).Select(row => new DatabaseRowDto(
            row.Id,
            row.Title,
            ReadValues(row.ValuesJson),
            row.SortOrder,
            string.IsNullOrWhiteSpace(row.Content) ? "<p></p>" : row.Content,
            row.CreatedAt,
            row.UpdatedAt)).ToList();
        rows = await ApplyRollupsAsync(userId, item, properties, rows, ct);
        rows = ApplyComputed(item, properties, rows);
        var views = item.SavedViews
            .Where(view => view.UserId == viewerId)
            .OrderBy(view => view.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(view => new DatabaseSavedViewDto(view.Id, view.Name, view.View, view.Filter, view.SortKey, view.SortDesc))
            .ToList();
        var templates = item.Templates
            .OrderBy(template => template.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(template => new DatabaseRowTemplateDto(
                template.Id,
                template.Name,
                template.Title,
                ReadValues(template.ValuesJson),
                template.Content))
            .ToList();
        var people = await PeopleAsync(userId, ct);
        return new DatabaseDto(
            item.Id,
            item.Title,
            item.View,
            item.UpdatedAt,
            properties,
            rows,
            item.Filter,
            item.SortKey,
            item.SortDesc,
            views,
            templates,
            ReadActions(item.ActionsJson),
            people,
            item.FormEnabled ? item.FormToken : null,
            item.FormEnabled,
            ReadAutomations(item.AutomationsJson),
            item.ChartGroup);
    }

    private static DatabasePropertyDto MapProperty(DatabaseProperty property)
    {
        Guid? target = property.Kind == "relation" && Guid.TryParse(property.Options, out var id) ? id : null;
        string? relation = null;
        string? rollupProperty = null;
        string? op = null;
        if (property.Kind == "rollup")
        {
            var parts = (property.Options ?? "").Split('|');
            relation = parts.ElementAtOrDefault(0);
            rollupProperty = parts.ElementAtOrDefault(1);
            op = parts.ElementAtOrDefault(2);
        }

        return new DatabasePropertyDto(
            property.Id,
            property.Name,
            property.Kind,
            property.Kind is "select" or "multi" or "status" ? SplitOptions(property.Options)
                : property.Kind == "relation" && !string.IsNullOrWhiteSpace(property.Options) ? [property.Options] : [],
            property.SortOrder,
            target,
            relation,
            rollupProperty,
            op,
            property.Kind == "formula" ? property.Options : null);
    }

    private async Task<List<DatabaseRowDto>> ApplyRollupsAsync(
        string userId,
        VaultDatabase item,
        IReadOnlyList<DatabasePropertyDto> properties,
        List<DatabaseRowDto> rows,
        CancellationToken ct)
    {
        var rollups = properties.Where(property => property.Kind == "rollup").ToList();
        if (rollups.Count == 0)
        {
            return rows;
        }

        var relatedIds = new HashSet<Guid>();
        foreach (var rollup in rollups)
        {
            var relation = item.Properties.FirstOrDefault(property =>
                property.Kind == "relation" && string.Equals(property.Name, rollup.RollupRelation, StringComparison.OrdinalIgnoreCase));
            if (relation is null)
            {
                continue;
            }

            foreach (var row in rows)
            {
                if (!row.Values.TryGetValue(relation.Name, out var raw))
                {
                    continue;
                }

                foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (Guid.TryParse(part, out var linked))
                    {
                        relatedIds.Add(linked);
                    }
                }
            }
        }

        var related = relatedIds.Count == 0
            ? new Dictionary<Guid, DatabaseRow>()
            : await db.DatabaseRows.AsNoTracking()
                .Where(row => relatedIds.Contains(row.Id) && row.Database!.UserId == userId)
                .ToDictionaryAsync(row => row.Id, ct);

        return rows.Select(row =>
        {
            var values = new Dictionary<string, string>(row.Values, StringComparer.OrdinalIgnoreCase);
            foreach (var rollup in rollups)
            {
                values[rollup.Name] = ComputeRollup(item, rollup, row, related);
            }

            return row with { Values = values };
        }).ToList();
    }

    private static string ComputeRollup(
        VaultDatabase item,
        DatabasePropertyDto rollup,
        DatabaseRowDto row,
        IReadOnlyDictionary<Guid, DatabaseRow> related)
    {
        var relation = item.Properties.FirstOrDefault(property =>
            property.Kind == "relation" && string.Equals(property.Name, rollup.RollupRelation, StringComparison.OrdinalIgnoreCase));
        if (relation is null || !row.Values.TryGetValue(relation.Name, out var raw) || string.IsNullOrWhiteSpace(raw))
        {
            return rollup.RollupOp == "count" ? "0" : "";
        }

        var linked = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => Guid.TryParse(part, out var id) && related.TryGetValue(id, out var found) ? found : null)
            .Where(found => found is not null)
            .Cast<DatabaseRow>()
            .ToList();
        var op = rollup.RollupOp ?? "count";
        if (op == "count")
        {
            return linked.Count.ToString();
        }

        if (op == "show")
        {
            var labels = linked.Select(found =>
            {
                if (string.IsNullOrWhiteSpace(rollup.RollupProperty) || rollup.RollupProperty == "title")
                {
                    return found.Title;
                }

                var values = ReadValues(found.ValuesJson);
                return values.TryGetValue(rollup.RollupProperty, out var value) ? value : found.Title;
            });
            return string.Join(", ", labels);
        }

        var numbers = linked.Select(found =>
        {
            var values = ReadValues(found.ValuesJson);
            return values.TryGetValue(rollup.RollupProperty ?? "", out var value) && decimal.TryParse(value, out var number) ? number : (decimal?)null;
        }).Where(number => number is not null).Select(number => number!.Value).ToList();
        if (numbers.Count == 0)
        {
            return "";
        }

        return op switch
        {
            "sum" => numbers.Sum().ToString(System.Globalization.CultureInfo.InvariantCulture),
            "avg" => (numbers.Average()).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
            "min" => numbers.Min().ToString(System.Globalization.CultureInfo.InvariantCulture),
            "max" => numbers.Max().ToString(System.Globalization.CultureInfo.InvariantCulture),
            _ => linked.Count.ToString()
        };
    }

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

            if (DatabaseRules.ComputedKinds.Contains(property.Kind))
            {
                continue;
            }

            if (property.Kind is "select" or "status")
            {
                var options = SplitOptions(property.Options);
                if (options.Count > 0 && !options.Contains(value, StringComparer.OrdinalIgnoreCase))
                {
                    throw new ValidationException("Choose one of the listed options.");
                }
            }
            else if (property.Kind == "multi")
            {
                var options = SplitOptions(property.Options);
                var picked = value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (picked.Count == 0)
                {
                    continue;
                }

                if (options.Count > 0 && picked.Any(option => !options.Contains(option, StringComparer.OrdinalIgnoreCase)))
                {
                    throw new ValidationException("Choose one of the listed options.");
                }

                value = string.Join('|', picked);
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
            else if (property.Kind == "url")
            {
                if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
                {
                    throw new ValidationException("Enter a valid link.");
                }

                value = uri.ToString();
            }
            else if (property.Kind == "file")
            {
                var fileId = value.Split('|', 2)[0];
                if (!Guid.TryParse(fileId, out _))
                {
                    throw new ValidationException("Choose a file for this row.");
                }
            }
            else if (property.Kind == "person")
            {
                if (!Guid.TryParse(value, out _))
                {
                    throw new ValidationException("Choose a person for this row.");
                }
            }
            else if (property.Kind == "relation")
            {
                var ids = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(part => Guid.TryParse(part, out var id) ? id : Guid.Empty)
                    .Where(id => id != Guid.Empty)
                    .Distinct()
                    .Take(20)
                    .ToList();
                if (ids.Count == 0)
                {
                    continue;
                }

                value = string.Join(',', ids.Select(id => id.ToString("D")));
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

    private async Task EnsureLinksAsync(string userId, VaultDatabase item, Dictionary<string, string> values, CancellationToken ct)
    {
        foreach (var property in item.Properties)
        {
            if (!values.TryGetValue(property.Name, out var value) || string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            if (property.Kind == "file")
            {
                var fileId = Guid.Parse(value.Split('|', 2)[0]);
                if (!await db.VaultFiles.AnyAsync(file => file.UserId == userId && file.Id == fileId, ct))
                {
                    throw new ValidationException("Choose a file for this row.");
                }
            }
            else if (property.Kind == "relation" && Guid.TryParse(property.Options, out var targetId))
            {
                var ids = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(Guid.Parse)
                    .ToList();
                var found = await db.DatabaseRows.CountAsync(row => row.DatabaseId == targetId && ids.Contains(row.Id), ct);
                if (found != ids.Count)
                {
                    throw new ValidationException("Choose rows from the linked database.");
                }
            }
        }
    }

    private async Task<string?> OptionsForAsync(string userId, Guid databaseId, string kind, IReadOnlyList<string>? options, CancellationToken ct)
    {
        if (kind is "select" or "multi" or "status")
        {
            return JoinOptions(options);
        }

        if (kind == "formula")
        {
            var formula = options?.FirstOrDefault()?.Trim() ?? "";
            DatabaseFormula.Require(formula);
            return formula;
        }

        if (kind == "rollup")
        {
            var relationName = options?.ElementAtOrDefault(0)?.Trim() ?? "";
            var targetProperty = options?.ElementAtOrDefault(1)?.Trim() ?? "";
            var op = (options?.ElementAtOrDefault(2) ?? "count").Trim().ToLowerInvariant();
            if (!DatabaseRules.RollupOps.Contains(op))
            {
                throw new ValidationException("Choose a rollup calculation.");
            }

            var relation = await db.DatabaseProperties.AsNoTracking()
                .FirstOrDefaultAsync(property => property.DatabaseId == databaseId && property.Kind == "relation" && property.Name == relationName, ct);
            if (relation is null)
            {
                throw new ValidationException("Choose a relation property for this rollup.");
            }

            if (op != "count" && string.IsNullOrWhiteSpace(targetProperty))
            {
                throw new ValidationException("Choose a property from the linked database.");
            }

            return string.Join('|', relation.Name, targetProperty, op);
        }

        if (kind != "relation")
        {
            return null;
        }

        var raw = options?.FirstOrDefault()?.Trim();
        if (!Guid.TryParse(raw, out var targetId) || targetId == databaseId)
        {
            throw new ValidationException("Choose another database for this relation.");
        }

        var exists = await db.Databases.AnyAsync(item => item.UserId == userId && item.Id == targetId, ct);
        if (!exists)
        {
            throw new ValidationException("That database is gone.");
        }

        return targetId.ToString("D");
    }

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

    private static string UniqueTitle(string name, HashSet<string> used)
    {
        var root = string.IsNullOrWhiteSpace(name) ? "Table" : name.Trim();
        if (root.Length > PlannerRules.TitleMax)
        {
            root = root[..PlannerRules.TitleMax];
        }

        var title = root;
        var n = 2;
        while (!used.Add(title))
        {
            var suffix = " " + n++;
            title = root.Length + suffix.Length <= PlannerRules.TitleMax
                ? root + suffix
                : root[..(PlannerRules.TitleMax - suffix.Length)] + suffix;
        }

        return title;
    }

    private static string UniqueName(string name, HashSet<string> used)
    {
        var root = string.IsNullOrWhiteSpace(name) ? "column" : name.Trim();
        if (root.Length > 40)
        {
            root = root[..40];
        }

        var candidate = root;
        var n = 2;
        while (!used.Add(candidate))
        {
            var suffix = n++.ToString();
            candidate = root.Length + suffix.Length <= 40 ? root + suffix : root[..(40 - suffix.Length)] + suffix;
        }

        return candidate;
    }

    private static SqlDumpColumn? TitleColumn(SqlDumpTable table, IReadOnlyList<SqlDumpColumn> columns)
    {
        string[] preferred = ["name", "title", "label", "nazov", "názov"];
        foreach (var name in preferred)
        {
            var match = columns.FirstOrDefault(column => string.Equals(column.Name, name, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match;
            }
        }

        var links = table.ForeignKeys.Select(key => key.Column).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return columns.FirstOrDefault(column => column.Kind == "text" && !column.PrimaryKey && !links.Contains(column.Name))
            ?? columns.FirstOrDefault(column => !column.PrimaryKey && !links.Contains(column.Name))
            ?? columns.FirstOrDefault();
    }

    private static string RowTitle(
        IReadOnlyDictionary<string, string> values,
        string? titleName,
        string? pkName,
        int index)
    {
        if (titleName is not null && values.TryGetValue(titleName, out var titled) && !string.IsNullOrWhiteSpace(titled))
        {
            return titled.Length <= PlannerRules.TitleMax ? titled : titled[..PlannerRules.TitleMax];
        }

        if (pkName is not null && values.TryGetValue(pkName, out var key) && !string.IsNullOrWhiteSpace(key))
        {
            return key.Length <= PlannerRules.TitleMax ? key : key[..PlannerRules.TitleMax];
        }

        return "Row " + index;
    }
}
