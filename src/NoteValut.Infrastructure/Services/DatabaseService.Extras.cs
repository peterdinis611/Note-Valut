using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Application.Validation;
using NoteValut.Domain.Entities;

namespace NoteValut.Infrastructure.Services;

public sealed partial class DatabaseService
{
    public async Task<DatabaseRowPageDto?> GetRowPageAsync(string userId, Guid id, Guid rowId, CancellationToken ct = default)
    {
        var database = await GetAsync(userId, id, ct);
        if (database is null)
        {
            return null;
        }

        var row = database.Rows.FirstOrDefault(item => item.Id == rowId);
        if (row is null)
        {
            return null;
        }

        var comments = await ListRowCommentsAsync(userId, id, rowId, ct);
        return new DatabaseRowPageDto(database, row, comments);
    }

    public async Task<DatabaseDto?> SaveSavedViewAsync(
        string userId,
        Guid id,
        string viewerId,
        SaveDatabaseSavedViewRequest request,
        CancellationToken ct = default)
    {
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        var name = (request.Name ?? "").Trim();
        if (name.Length is 0 or > 40)
        {
            throw new ValidationException("Name this view.");
        }

        var existing = item.SavedViews.FirstOrDefault(view =>
            view.UserId == viewerId && string.Equals(view.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            if (item.SavedViews.Count(view => view.UserId == viewerId) >= 12)
            {
                throw new ValidationException("You can keep at most 12 saved views.");
            }

            existing = new DatabaseSavedView
            {
                DatabaseId = item.Id,
                UserId = viewerId,
                Name = name
            };
            db.DatabaseSavedViews.Add(existing);
        }

        existing.View = DatabaseRules.NormalizeView(request.View);
        existing.Filter = Clip(request.Filter, 120);
        existing.SortKey = Clip(request.SortKey, 40);
        existing.SortDesc = request.SortDesc;
        existing.UpdatedAt = DateTimeOffset.UtcNow;
        item.UpdatedAt = existing.UpdatedAt;
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, viewerId, ct);
    }

    public async Task<DatabaseDto?> DeleteSavedViewAsync(string userId, Guid id, string viewerId, Guid viewId, CancellationToken ct = default)
    {
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        var view = item.SavedViews.FirstOrDefault(candidate => candidate.Id == viewId && candidate.UserId == viewerId);
        if (view is not null)
        {
            db.DatabaseSavedViews.Remove(view);
            await db.SaveChangesAsync(ct);
        }

        return await GetAsync(userId, id, viewerId, ct);
    }

    public async Task<DatabaseDto?> SaveTemplateAsync(string userId, Guid id, SaveDatabaseRowTemplateRequest request, CancellationToken ct = default)
    {
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        if (item.Templates.Count >= 20)
        {
            throw new ValidationException("A database can have at most 20 row templates.");
        }

        var name = (request.Name ?? "").Trim();
        var title = (request.Title ?? "").Trim();
        if (name.Length is 0 or > 40 || title.Length is 0 or > PlannerRules.TitleMax)
        {
            throw new ValidationException("A row template needs a name.");
        }

        var values = CleanValues(item, request.Values);
        db.DatabaseRowTemplates.Add(new DatabaseRowTemplate
        {
            DatabaseId = item.Id,
            UserId = userId,
            Name = name,
            Title = title,
            ValuesJson = WriteValues(values),
            Content = NoteHtmlSanitizer.Clean(request.Content)
        });
        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<DatabaseDto?> DeleteTemplateAsync(string userId, Guid id, Guid templateId, CancellationToken ct = default)
    {
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        var template = item.Templates.FirstOrDefault(candidate => candidate.Id == templateId);
        if (template is not null)
        {
            db.DatabaseRowTemplates.Remove(template);
            await db.SaveChangesAsync(ct);
        }

        return await GetAsync(userId, id, ct);
    }

    public async Task<string> ExportCsvAsync(string userId, Guid id, CancellationToken ct = default)
    {
        var item = await GetAsync(userId, id, ct) ?? throw new ValidationException("That database is gone.");
        var csv = new StringBuilder();
        csv.Append("Title");
        foreach (var property in item.Properties)
        {
            csv.Append(',').Append(Quote(property.Name));
        }

        csv.AppendLine();
        foreach (var row in item.Rows)
        {
            csv.Append(Quote(row.Title));
            foreach (var property in item.Properties)
            {
                var value = row.Values.TryGetValue(property.Name, out var stored) ? stored : "";
                csv.Append(',').Append(Quote(value));
            }

            csv.AppendLine();
        }

        return csv.ToString();
    }

    public async Task<CsvImportResultDto> ImportCsvAsync(string userId, Guid id, string csv, CancellationToken ct = default)
    {
        var item = await LoadAsync(userId, id, tracking: true, ct) ?? throw new ValidationException("That database is gone.");
        var table = ParseCsv(csv);
        if (table.Count == 0)
        {
            throw new ValidationException("Choose a CSV file with a header row.");
        }

        var headers = table[0];
        var warnings = new List<string>();
        var added = 0;
        var skipped = 0;
        for (var index = 1; index < table.Count; index++)
        {
            if (item.Rows.Count >= PlannerRules.DatabaseRowMax)
            {
                skipped += table.Count - index;
                warnings.Add("Some rows were skipped because a table can have at most 200 rows.");
                break;
            }

            var cells = table[index];
            var title = Cell(headers, cells, "Title") ?? Cell(headers, cells, "Name") ?? cells.ElementAtOrDefault(0) ?? "";
            title = title.Trim();
            if (title.Length == 0)
            {
                skipped++;
                continue;
            }

            if (title.Length > PlannerRules.TitleMax)
            {
                title = title[..PlannerRules.TitleMax];
            }

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in item.Properties)
            {
                if (DatabaseRules.ComputedKinds.Contains(property.Kind))
                {
                    continue;
                }

                var raw = Cell(headers, cells, property.Name);
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    values[property.Name] = raw.Trim();
                }
            }

            try
            {
                var clean = CleanValues(item, values);
                db.DatabaseRows.Add(new DatabaseRow
                {
                    DatabaseId = item.Id,
                    Title = title,
                    ValuesJson = WriteValues(clean),
                    SortOrder = item.Rows.Count == 0 ? added : item.Rows.Max(row => row.SortOrder) + added + 1
                });
                added++;
            }
            catch (ValidationException ex)
            {
                skipped++;
                warnings.Add(ex.Message);
            }
        }

        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return new CsvImportResultDto(added, skipped, warnings.Distinct(StringComparer.Ordinal).ToList());
    }

    public async Task<DatabaseDto?> SaveActionAsync(string userId, Guid id, SaveDatabaseActionRequest request, CancellationToken ct = default)
    {
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        var name = (request.Name ?? "").Trim();
        if (name.Length is 0 or > 40)
        {
            throw new ValidationException("Name this button.");
        }

        var steps = (request.Steps ?? [])
            .Select(step => new DatabaseActionStepDto(
                (step.Kind ?? "").Trim().ToLowerInvariant(),
                (step.Property ?? "").Trim(),
                step.Value,
                step.Days))
            .Where(step => step.Kind is "set" or "shiftdate")
            .Take(6)
            .ToList();
        if (steps.Count == 0)
        {
            throw new ValidationException("Add at least one step to this button.");
        }

        var actions = ReadActions(item.ActionsJson).ToList();
        if (actions.Count >= 8)
        {
            throw new ValidationException("A database can have at most 8 buttons.");
        }

        actions.Add(new DatabaseActionDto(Guid.NewGuid(), name, steps));
        item.ActionsJson = JsonSerializer.Serialize(actions);
        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<DatabaseDto?> DeleteActionAsync(string userId, Guid id, Guid actionId, CancellationToken ct = default)
    {
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        var actions = ReadActions(item.ActionsJson).Where(action => action.Id != actionId).ToList();
        item.ActionsJson = JsonSerializer.Serialize(actions);
        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<DatabaseDto?> RunActionAsync(string userId, Guid id, Guid rowId, Guid actionId, CancellationToken ct = default)
    {
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        var action = ReadActions(item.ActionsJson).FirstOrDefault(candidate => candidate.Id == actionId)
            ?? throw new ValidationException("That button is gone.");
        var row = item.Rows.FirstOrDefault(candidate => candidate.Id == rowId)
            ?? throw new ValidationException("That row is gone.");
        var before = ReadValues(row.ValuesJson);
        var values = ReadValues(row.ValuesJson);
        await ApplyStepsAsync(userId, item, row, values, action.Steps, ct);
        row.ValuesJson = WriteValues(CleanValues(item, values));
        row.UpdatedAt = DateTimeOffset.UtcNow;
        item.UpdatedAt = row.UpdatedAt;
        await db.SaveChangesAsync(ct);
        await ApplyAutomationsAsync(userId, item, row, before, values, ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<DatabaseDto?> SaveAutomationAsync(string userId, Guid id, SaveDatabaseAutomationRequest request, CancellationToken ct = default)
    {
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        var name = (request.Name ?? "").Trim();
        var trigger = (request.Trigger ?? "").Trim().ToLowerInvariant();
        var property = (request.Property ?? "").Trim();
        if (name.Length is 0 or > 40)
        {
            throw new ValidationException("Name this automation.");
        }

        if (trigger is not ("status" or "date"))
        {
            throw new ValidationException("Choose a status or date trigger.");
        }

        if (item.Properties.All(candidate => !string.Equals(candidate.Name, property, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ValidationException("Choose a property for this trigger.");
        }

        var steps = NormalizeSteps(request.Steps, allowNotify: true);
        if (steps.Count == 0)
        {
            throw new ValidationException("Add at least one step to this automation.");
        }

        var automations = ReadAutomations(item.AutomationsJson).ToList();
        if (automations.Count >= 8)
        {
            throw new ValidationException("A database can have at most 8 automations.");
        }

        automations.Add(new DatabaseAutomationDto(Guid.NewGuid(), name, trigger, property, Clip(request.Match, 40), steps));
        item.AutomationsJson = JsonSerializer.Serialize(automations);
        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<DatabaseDto?> DeleteAutomationAsync(string userId, Guid id, Guid automationId, CancellationToken ct = default)
    {
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        var automations = ReadAutomations(item.AutomationsJson).Where(candidate => candidate.Id != automationId).ToList();
        item.AutomationsJson = JsonSerializer.Serialize(automations);
        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<DatabaseDto?> SaveFormAsync(string userId, Guid id, SaveDatabaseFormRequest request, CancellationToken ct = default)
    {
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        item.FormEnabled = request.Enabled;
        if (request.Enabled && string.IsNullOrWhiteSpace(item.FormToken))
        {
            item.FormToken = Convert.ToHexString(Guid.NewGuid().ToByteArray()).ToLowerInvariant();
        }

        if (!request.Enabled)
        {
            item.FormToken = null;
        }

        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<DatabaseDto?> SaveChartAsync(string userId, Guid id, SaveDatabaseChartRequest request, CancellationToken ct = default)
    {
        var item = await LoadAsync(userId, id, tracking: true, ct);
        if (item is null)
        {
            return null;
        }

        item.ChartGroup = Clip(request.Group, 40);
        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, id, ct);
    }

    public async Task<PublicFormDto?> ReadFormAsync(string token, CancellationToken ct = default)
    {
        var item = await FindFormAsync(token, ct);
        if (item is null)
        {
            return null;
        }

        var properties = item.Properties
            .OrderBy(property => property.SortOrder)
            .Where(property => !DatabaseRules.ComputedKinds.Contains(property.Kind) && property.Kind is not "file" and not "relation")
            .Select(MapProperty)
            .ToList();
        return new PublicFormDto(item.Title, properties);
    }

    public async Task SubmitFormAsync(string token, PublicFormSubmitRequest request, CancellationToken ct = default)
    {
        var item = await FindFormAsync(token, ct)
            ?? throw new ValidationException("That form is closed.");
        await AddRowAsync(item.UserId, item.Id, new SaveDatabaseRowRequest(request.Title, request.Values), ct);
    }

    public async Task<IReadOnlyList<DatabaseRowCommentDto>> ListRowCommentsAsync(string userId, Guid id, Guid rowId, CancellationToken ct = default)
    {
        var exists = await db.DatabaseRows.AsNoTracking()
            .AnyAsync(row => row.Id == rowId && row.DatabaseId == id && row.Database!.UserId == userId, ct);
        if (!exists)
        {
            return [];
        }

        var comments = await db.DatabaseRowComments.AsNoTracking()
            .Where(comment => comment.DatabaseId == id && comment.RowId == rowId)
            .ToListAsync(ct);
        return comments
            .OrderBy(comment => comment.CreatedAt)
            .Select(comment => new DatabaseRowCommentDto(
                comment.Id,
                comment.ParentId,
                comment.AuthorName,
                comment.Body,
                comment.CreatedAt,
                comment.ResolvedAt))
            .ToList();
    }

    public async Task<DatabaseRowCommentDto> SaveRowCommentAsync(
        string userId,
        Guid id,
        Guid rowId,
        string actorId,
        SaveDatabaseRowCommentRequest request,
        CancellationToken ct = default)
    {
        var row = await db.DatabaseRows.Include(item => item.Database)
            .FirstOrDefaultAsync(item => item.Id == rowId && item.DatabaseId == id && item.Database!.UserId == userId, ct)
            ?? throw new ValidationException("That row is gone.");
        var body = (request.Body ?? "").Trim();
        if (request.Resolve && request.Id is Guid resolveId)
        {
            var existing = await db.DatabaseRowComments.FirstOrDefaultAsync(comment => comment.Id == resolveId && comment.RowId == rowId, ct)
                ?? throw new ValidationException("That comment is gone.");
            existing.ResolvedAt = existing.ResolvedAt is null ? DateTimeOffset.UtcNow : null;
            existing.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return new DatabaseRowCommentDto(existing.Id, existing.ParentId, existing.AuthorName, existing.Body, existing.CreatedAt, existing.ResolvedAt);
        }

        if (body.Length == 0)
        {
            throw new ValidationException("Write a comment.");
        }

        if (body.Length > PlannerRules.NoteCommentMax)
        {
            throw new ValidationException($"A comment can be at most {PlannerRules.NoteCommentMax} characters.");
        }

        var actor = await users.FindByIdAsync(actorId);
        var comment = new DatabaseRowComment
        {
            UserId = userId,
            DatabaseId = id,
            RowId = rowId,
            ParentId = request.ParentId,
            AuthorId = actorId,
            AuthorName = actor?.DisplayName ?? actor?.Email ?? "",
            Body = body
        };
        db.DatabaseRowComments.Add(comment);
        await db.SaveChangesAsync(ct);
        await inbox.NotifyCommentAsync(actorId, userId, row.Title, $"/databases/{id}/rows/{rowId}", body, ct);
        await inbox.NotifyMentionsAsync(actorId, userId, ContentKinds.Database, id, row.Title, $"/databases/{id}/rows/{rowId}", body, ct);
        return new DatabaseRowCommentDto(comment.Id, comment.ParentId, comment.AuthorName, comment.Body, comment.CreatedAt, comment.ResolvedAt);
    }

    public async Task<bool> DeleteRowCommentAsync(string userId, Guid id, Guid rowId, Guid commentId, string actorId, CancellationToken ct = default)
    {
        var comment = await db.DatabaseRowComments.FirstOrDefaultAsync(
            item => item.Id == commentId && item.RowId == rowId && item.DatabaseId == id && item.UserId == userId, ct);
        if (comment is null)
        {
            return false;
        }

        if (comment.AuthorId != actorId && userId != actorId)
        {
            throw new ValidationException("You can remove only your own comment.");
        }

        var replies = await db.DatabaseRowComments.Where(item => item.ParentId == comment.Id).ToListAsync(ct);
        db.DatabaseRowComments.RemoveRange(replies);
        db.DatabaseRowComments.Remove(comment);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<DatabasePersonDto>> PeopleAsync(string userId, CancellationToken ct = default)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal) { userId };
        var shares = await db.ContentShares.AsNoTracking()
            .Where(share => share.OwnerId == userId)
            .Select(share => share.Role)
            .Distinct()
            .ToListAsync(ct);
        foreach (var user in users.Users.AsNoTracking())
        {
            if (user.Id == userId)
            {
                ids.Add(user.Id);
                continue;
            }

            var roles = await users.GetRolesAsync(user);
            if (roles.Any(role => shares.Contains(role)))
            {
                ids.Add(user.Id);
            }
        }

        var people = new List<DatabasePersonDto>();
        foreach (var id in ids)
        {
            var user = await users.FindByIdAsync(id);
            if (user is null)
            {
                continue;
            }

            people.Add(new DatabasePersonDto(user.Id, string.IsNullOrWhiteSpace(user.DisplayName) ? user.Email ?? user.Id : user.DisplayName));
        }

        return people.OrderBy(person => person.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static List<DatabaseRowDto> ApplyComputed(
        VaultDatabase item,
        IReadOnlyList<DatabasePropertyDto> properties,
        List<DatabaseRowDto> rows)
    {
        return rows.Select(row =>
        {
            var values = new Dictionary<string, string>(row.Values, StringComparer.OrdinalIgnoreCase);
            foreach (var property in properties)
            {
                if (property.Kind == "created")
                {
                    values[property.Name] = row.CreatedAt == default ? "" : row.CreatedAt.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                }
                else if (property.Kind == "edited")
                {
                    values[property.Name] = row.UpdatedAt == default ? "" : row.UpdatedAt.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                }
            }

            foreach (var property in properties.Where(candidate => candidate.Kind == "formula"))
            {
                values[property.Name] = DatabaseFormula.Evaluate(property.Formula, values, row.Title);
            }

            return row with { Values = values };
        }).ToList();
    }

    private async Task ApplyAutomationsAsync(
        string userId,
        VaultDatabase item,
        DatabaseRow row,
        IReadOnlyDictionary<string, string> before,
        Dictionary<string, string> after,
        CancellationToken ct)
    {
        var automations = ReadAutomations(item.AutomationsJson);
        if (automations.Count == 0)
        {
            return;
        }

        var changed = false;
        foreach (var automation in automations)
        {
            var property = item.Properties.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, automation.Property, StringComparison.OrdinalIgnoreCase));
            if (property is null)
            {
                continue;
            }

            if (automation.Trigger == "status" && property.Kind is not ("status" or "select"))
            {
                continue;
            }

            if (automation.Trigger == "date" && property.Kind is not ("date" or "created" or "edited"))
            {
                continue;
            }

            before.TryGetValue(property.Name, out var previous);
            after.TryGetValue(property.Name, out var next);
            if (string.Equals(previous ?? "", next ?? "", StringComparison.Ordinal))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(automation.Match)
                && !string.Equals(next, automation.Match, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            await ApplyStepsAsync(userId, item, row, after, automation.Steps, ct);
            changed = true;
        }

        if (changed)
        {
            row.ValuesJson = WriteValues(CleanValues(item, after));
            row.UpdatedAt = DateTimeOffset.UtcNow;
            item.UpdatedAt = row.UpdatedAt;
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task ApplyStepsAsync(
        string userId,
        VaultDatabase item,
        DatabaseRow row,
        Dictionary<string, string> values,
        IReadOnlyList<DatabaseActionStepDto> steps,
        CancellationToken ct)
    {
        foreach (var step in steps)
        {
            if (step.Kind == "task")
            {
                db.Tasks.Add(new PlannerTask
                {
                    UserId = userId,
                    Title = string.IsNullOrWhiteSpace(step.Value) ? row.Title : step.Value.Trim(),
                    Status = Domain.Enums.WorkStatus.Todo
                });
                continue;
            }

            if (step.Kind == "inbox")
            {
                await inbox.NotifyCommentAsync("automation", userId, row.Title, $"/databases/{item.Id}/rows/{row.Id}", step.Value ?? row.Title, ct);
                continue;
            }

            var property = item.Properties.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, step.Property, StringComparison.OrdinalIgnoreCase));
            if (property is null || DatabaseRules.ComputedKinds.Contains(property.Kind))
            {
                continue;
            }

            if (step.Kind == "set")
            {
                values[property.Name] = step.Value ?? "";
            }
            else if (step.Kind == "shiftdate")
            {
                var current = values.TryGetValue(property.Name, out var stored) ? stored : "";
                if (!DateOnly.TryParse(current, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    date = DateOnly.FromDateTime(DateTime.UtcNow);
                }

                values[property.Name] = date.AddDays(step.Days == 0 ? 1 : step.Days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
        }
    }

    private static List<DatabaseActionStepDto> NormalizeSteps(IReadOnlyList<DatabaseActionStepDto>? steps, bool allowNotify)
    {
        var allowed = allowNotify
            ? new HashSet<string>(StringComparer.Ordinal) { "set", "shiftdate", "task", "inbox" }
            : new HashSet<string>(StringComparer.Ordinal) { "set", "shiftdate" };
        return (steps ?? [])
            .Select(step => new DatabaseActionStepDto(
                (step.Kind ?? "").Trim().ToLowerInvariant(),
                (step.Property ?? "").Trim(),
                step.Value,
                step.Days))
            .Where(step => allowed.Contains(step.Kind))
            .Take(6)
            .ToList();
    }

    private async Task<VaultDatabase?> FindFormAsync(string token, CancellationToken ct)
    {
        var clean = (token ?? "").Trim();
        if (clean.Length is < 16 or > 64)
        {
            return null;
        }

        return await db.Databases
            .Include(item => item.Properties)
            .FirstOrDefaultAsync(item => item.FormEnabled && item.FormToken == clean, ct);
    }

    private static IReadOnlyList<DatabaseAutomationDto> ReadAutomations(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<DatabaseAutomationDto>>(json, Json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static IReadOnlyList<DatabaseActionDto> ReadActions(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<DatabaseActionDto>>(json, Json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string? Clip(string? value, int max)
    {
        var text = value?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return text.Length <= max ? text : text[..max];
    }

    private static string Quote(string value)
    {
        var text = value ?? "";
        if (text.Contains('"') || text.Contains(',') || text.Contains('\n') || text.Contains('\r'))
        {
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }

        return text;
    }

    private static string? Cell(IReadOnlyList<string> headers, IReadOnlyList<string> cells, string name)
    {
        for (var i = 0; i < headers.Count; i++)
        {
            if (string.Equals(headers[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return i < cells.Count ? cells[i] : "";
            }
        }

        return null;
    }

    private static List<List<string>> ParseCsv(string csv)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        var text = csv.Replace("\r\n", "\n").Replace('\r', '\n');
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (ch == '"')
                {
                    quoted = false;
                }
                else
                {
                    cell.Append(ch);
                }

                continue;
            }

            if (ch == '"')
            {
                quoted = true;
            }
            else if (ch == ',')
            {
                row.Add(cell.ToString());
                cell.Clear();
            }
            else if (ch == '\n')
            {
                row.Add(cell.ToString());
                cell.Clear();
                if (row.Any(value => value.Length > 0))
                {
                    rows.Add(row);
                }

                row = [];
            }
            else
            {
                cell.Append(ch);
            }
        }

        row.Add(cell.ToString());
        if (row.Any(value => value.Length > 0))
        {
            rows.Add(row);
        }

        return rows;
    }
}
