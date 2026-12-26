using System.IO.Compression;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Data;

namespace NoteValut.Infrastructure.Services;

public sealed class VaultBackupService(NoteValutDbContext db, IHostEnvironment env, IConfiguration config) : IVaultBackupService
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public async Task<byte[]> ExportAsync(string userId, CancellationToken ct = default)
    {
        var pack = await ReadAsync(userId, ct);
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var manifest = zip.CreateEntry("vault.json");
            await using (var stream = manifest.Open())
            {
                await JsonSerializer.SerializeAsync(stream, pack, Json, ct);
            }

            foreach (var file in pack.NoteFiles)
            {
                await CopyFileAsync(zip, $"files/notes/{file.Id:N}", PathFor(userId, file.Id, vault: false), ct);
            }

            foreach (var file in pack.VaultFiles)
            {
                await CopyFileAsync(zip, $"files/vault/{file.Id:N}", PathFor(userId, file.Id, vault: true), ct);
            }

            foreach (var file in pack.TaskFiles)
            {
                await CopyFileAsync(zip, $"files/tasks/{file.Id:N}", TaskPath(userId, file.Id), ct);
            }
        }

        return buffer.ToArray();
    }

    public async Task RestoreAsync(string userId, Stream zip, CancellationToken ct = default)
    {
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true);
        var entry = archive.GetEntry("vault.json")
            ?? throw new ValidationException("This backup is missing its vault file.");
        await using var stream = entry.Open();
        var pack = await JsonSerializer.DeserializeAsync<VaultPack>(stream, Json, ct)
            ?? throw new ValidationException("This backup is missing its vault file.");
        if (pack.Version != 1)
        {
            throw new ValidationException("This backup version cannot be restored.");
        }

        await WipeAsync(userId, ct);
        var map = new Dictionary<Guid, Guid>();
        Guid MapId(Guid id)
        {
            if (!map.TryGetValue(id, out var next))
            {
                next = Guid.NewGuid();
                map[id] = next;
            }

            return next;
        }

        Guid? MapOpt(Guid? id) => id is { } value ? MapId(value) : null;

        var pendingFolders = pack.Folders.ToList();
        var placedFolders = new HashSet<Guid>();
        while (pendingFolders.Count > 0)
        {
            var ready = pendingFolders.Where(item => item.ParentId is null || placedFolders.Contains(item.ParentId.Value)).ToList();
            if (ready.Count == 0)
            {
                ready = pendingFolders.ToList();
            }

            foreach (var folder in ready)
            {
                db.Folders.Add(new Folder
                {
                    Id = MapId(folder.Id),
                    UserId = userId,
                    Name = folder.Name,
                    ParentId = folder.ParentId is { } parent && placedFolders.Contains(parent) ? MapId(parent) : null,
                    Kind = folder.Kind,
                    CreatedAt = folder.CreatedAt,
                    UpdatedAt = folder.UpdatedAt
                });
                placedFolders.Add(folder.Id);
                pendingFolders.Remove(folder);
            }
        }

        foreach (var tag in pack.Tags)
        {
            db.Tags.Add(new Tag
            {
                Id = MapId(tag.Id),
                UserId = userId,
                Name = tag.Name,
                Color = tag.Color,
                CreatedAt = tag.CreatedAt,
                UpdatedAt = tag.UpdatedAt
            });
        }

        foreach (var habit in pack.Habits)
        {
            db.Habits.Add(new Habit
            {
                Id = MapId(habit.Id),
                UserId = userId,
                Title = habit.Title,
                Recurrence = habit.Recurrence,
                Weekday = habit.Weekday,
                Priority = habit.Priority,
                IsActive = habit.IsActive,
                CreatedAt = habit.CreatedAt,
                UpdatedAt = habit.UpdatedAt
            });
        }

        foreach (var check in pack.HabitChecks)
        {
            db.HabitChecks.Add(new HabitCheck
            {
                Id = MapId(check.Id),
                HabitId = MapId(check.HabitId),
                Date = check.Date
            });
        }

        foreach (var block in pack.SyncedBlocks)
        {
            db.SyncedBlocks.Add(new SyncedBlock
            {
                Id = MapId(block.Id),
                UserId = userId,
                Content = block.Content,
                CreatedAt = block.CreatedAt,
                UpdatedAt = block.UpdatedAt
            });
        }

        foreach (var note in pack.Notes.OrderBy(item => item.ParentId is null ? 0 : 1))
        {
            db.Notes.Add(new Note
            {
                Id = MapId(note.Id),
                UserId = userId,
                Title = note.Title,
                Content = note.Content,
                SearchText = note.SearchText,
                FolderId = MapOpt(note.FolderId),
                ParentId = MapOpt(note.ParentId),
                ShareToken = null,
                SharedAt = null,
                DeletedAt = note.DeletedAt,
                PinnedAt = note.PinnedAt,
                LockedAt = note.LockedAt,
                DailyOn = note.DailyOn,
                Icon = note.Icon,
                Cover = note.Cover,
                CreatedAt = note.CreatedAt,
                UpdatedAt = note.UpdatedAt
            });
        }

        foreach (var block in pack.NoteBlocks)
        {
            db.NoteBlocks.Add(new NoteBlock
            {
                Id = MapId(block.Id),
                NoteId = MapId(block.NoteId),
                Kind = block.Kind,
                Text = block.Text,
                IsChecked = block.IsChecked,
                SortOrder = block.SortOrder
            });
        }

        foreach (var link in pack.NoteTags)
        {
            db.NoteTags.Add(new NoteTag { NoteId = MapId(link.NoteId), TagId = MapId(link.TagId) });
        }

        foreach (var file in pack.NoteFiles)
        {
            var id = MapId(file.Id);
            db.NoteFiles.Add(new NoteFile
            {
                Id = id,
                UserId = userId,
                NoteId = MapId(file.NoteId),
                FileName = file.FileName,
                ContentType = file.ContentType,
                Size = file.Size,
                Kind = file.Kind,
                CreatedAt = file.CreatedAt,
                UpdatedAt = file.UpdatedAt
            });
            await RestoreFileAsync(archive, $"files/notes/{file.Id:N}", PathFor(userId, id, vault: false), ct);
        }

        foreach (var link in pack.NoteLinks)
        {
            db.NoteLinks.Add(new NoteLink
            {
                Id = MapId(link.Id),
                UserId = userId,
                SourceId = MapId(link.SourceId),
                TargetId = MapId(link.TargetId),
                Label = link.Label,
                CreatedAt = link.CreatedAt,
                UpdatedAt = link.UpdatedAt
            });
        }

        foreach (var revision in pack.NoteRevisions)
        {
            db.NoteRevisions.Add(new NoteRevision
            {
                Id = MapId(revision.Id),
                UserId = userId,
                NoteId = MapId(revision.NoteId),
                Title = revision.Title,
                Content = revision.Content,
                CreatedAt = revision.CreatedAt,
                UpdatedAt = revision.UpdatedAt
            });
        }

        foreach (var comment in pack.NoteComments)
        {
            db.NoteComments.Add(new NoteComment
            {
                Id = MapId(comment.Id),
                UserId = userId,
                NoteId = MapId(comment.NoteId),
                BlockId = comment.BlockId,
                ParentId = MapOpt(comment.ParentId),
                AuthorId = comment.AuthorId,
                AuthorName = comment.AuthorName,
                Body = comment.Body,
                ResolvedAt = comment.ResolvedAt,
                CreatedAt = comment.CreatedAt,
                UpdatedAt = comment.UpdatedAt
            });
        }

        foreach (var task in pack.Tasks)
        {
            db.Tasks.Add(new PlannerTask
            {
                Id = MapId(task.Id),
                UserId = userId,
                Title = task.Title,
                Description = task.Description,
                DueDate = task.DueDate,
                ReminderAt = task.ReminderAt,
                ReminderFiredAt = task.ReminderFiredAt,
                DeletedAt = task.DeletedAt,
                Priority = task.Priority,
                Status = task.Status,
                FolderId = MapOpt(task.FolderId),
                NoteId = MapOpt(task.NoteId),
                HabitId = MapOpt(task.HabitId),
                Recurrence = task.Recurrence,
                CreatedAt = task.CreatedAt,
                UpdatedAt = task.UpdatedAt
            });
        }

        foreach (var file in pack.TaskFiles)
        {
            var id = MapId(file.Id);
            db.TaskFiles.Add(new TaskFile
            {
                Id = id,
                UserId = userId,
                TaskId = MapId(file.TaskId),
                FileName = file.FileName,
                ContentType = file.ContentType,
                Size = file.Size,
                CreatedAt = file.CreatedAt,
                UpdatedAt = file.UpdatedAt
            });
            await RestoreFileAsync(archive, $"files/tasks/{file.Id:N}", TaskPath(userId, id), ct);
        }

        foreach (var sub in pack.Subtasks)
        {
            db.Subtasks.Add(new Subtask
            {
                Id = MapId(sub.Id),
                TaskId = MapId(sub.TaskId),
                Title = sub.Title,
                IsDone = sub.IsDone,
                SortOrder = sub.SortOrder
            });
        }

        foreach (var link in pack.TaskTags)
        {
            db.TaskTags.Add(new TaskTag { TaskId = MapId(link.TaskId), TagId = MapId(link.TagId) });
        }

        foreach (var item in pack.Events)
        {
            db.Events.Add(new CalendarEvent
            {
                Id = MapId(item.Id),
                UserId = userId,
                Title = item.Title,
                Start = item.Start,
                End = item.End,
                Description = item.Description,
                ReminderMinutesBefore = item.ReminderMinutesBefore,
                ReminderFiredAt = item.ReminderFiredAt,
                DeletedAt = item.DeletedAt,
                TaskId = MapOpt(item.TaskId),
                NoteId = MapOpt(item.NoteId),
                CreatedAt = item.CreatedAt,
                UpdatedAt = item.UpdatedAt
            });
        }

        foreach (var link in pack.EventTags)
        {
            db.EventTags.Add(new EventTag { EventId = MapId(link.EventId), TagId = MapId(link.TagId) });
        }

        foreach (var trip in pack.Trips)
        {
            db.Trips.Add(new Trip
            {
                Id = MapId(trip.Id),
                UserId = userId,
                Title = trip.Title,
                Destination = trip.Destination,
                StartDate = trip.StartDate,
                EndDate = trip.EndDate,
                Status = trip.Status,
                Summary = trip.Summary,
                DeletedAt = trip.DeletedAt,
                CreatedAt = trip.CreatedAt,
                UpdatedAt = trip.UpdatedAt
            });
        }

        foreach (var stop in pack.TripStops)
        {
            db.TripStops.Add(new TripStop
            {
                Id = MapId(stop.Id),
                TripId = MapId(stop.TripId),
                Date = stop.Date,
                Time = stop.Time,
                Place = stop.Place,
                Detail = stop.Detail,
                SortOrder = stop.SortOrder
            });
        }

        foreach (var item in pack.TripPackItems)
        {
            db.TripPackItems.Add(new TripPackItem
            {
                Id = MapId(item.Id),
                TripId = MapId(item.TripId),
                Label = item.Label,
                Packed = item.Packed,
                SortOrder = item.SortOrder
            });
        }

        foreach (var database in pack.Databases)
        {
            db.Databases.Add(new VaultDatabase
            {
                Id = MapId(database.Id),
                UserId = userId,
                Title = database.Title,
                View = database.View,
                Filter = database.Filter,
                SortKey = database.SortKey,
                SortDesc = database.SortDesc,
                ActionsJson = string.IsNullOrWhiteSpace(database.ActionsJson) ? "[]" : database.ActionsJson,
                DeletedAt = database.DeletedAt,
                CreatedAt = database.CreatedAt,
                UpdatedAt = database.UpdatedAt
            });
        }

        foreach (var property in pack.DatabaseProperties)
        {
            db.DatabaseProperties.Add(new DatabaseProperty
            {
                Id = MapId(property.Id),
                DatabaseId = MapId(property.DatabaseId),
                Name = property.Name,
                Kind = property.Kind,
                Options = property.Options,
                SortOrder = property.SortOrder
            });
        }

        foreach (var row in pack.DatabaseRows)
        {
            db.DatabaseRows.Add(new DatabaseRow
            {
                Id = MapId(row.Id),
                DatabaseId = MapId(row.DatabaseId),
                Title = row.Title,
                ValuesJson = row.ValuesJson,
                Content = string.IsNullOrWhiteSpace(row.Content) ? "<p></p>" : row.Content,
                SortOrder = row.SortOrder,
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.UpdatedAt
            });
        }

        foreach (var view in pack.DatabaseSavedViews)
        {
            db.DatabaseSavedViews.Add(new DatabaseSavedView
            {
                Id = MapId(view.Id),
                UserId = userId,
                DatabaseId = MapId(view.DatabaseId),
                Name = view.Name,
                View = view.View,
                Filter = view.Filter,
                SortKey = view.SortKey,
                SortDesc = view.SortDesc,
                CreatedAt = view.CreatedAt,
                UpdatedAt = view.UpdatedAt
            });
        }

        foreach (var template in pack.DatabaseRowTemplates)
        {
            db.DatabaseRowTemplates.Add(new DatabaseRowTemplate
            {
                Id = MapId(template.Id),
                UserId = userId,
                DatabaseId = MapId(template.DatabaseId),
                Name = template.Name,
                Title = template.Title,
                ValuesJson = template.ValuesJson,
                Content = template.Content,
                CreatedAt = template.CreatedAt,
                UpdatedAt = template.UpdatedAt
            });
        }

        foreach (var comment in pack.DatabaseRowComments)
        {
            db.DatabaseRowComments.Add(new DatabaseRowComment
            {
                Id = MapId(comment.Id),
                UserId = userId,
                DatabaseId = MapId(comment.DatabaseId),
                RowId = MapId(comment.RowId),
                ParentId = MapOpt(comment.ParentId),
                AuthorId = comment.AuthorId,
                AuthorName = comment.AuthorName,
                Body = comment.Body,
                ResolvedAt = comment.ResolvedAt,
                CreatedAt = comment.CreatedAt,
                UpdatedAt = comment.UpdatedAt
            });
        }

        foreach (var notice in pack.InboxItems)
        {
            db.InboxItems.Add(new InboxItem
            {
                Id = MapId(notice.Id),
                UserId = userId,
                Kind = notice.Kind,
                Title = notice.Title,
                Body = notice.Body,
                Href = notice.Href,
                ReadAt = notice.ReadAt,
                CreatedAt = notice.CreatedAt,
                UpdatedAt = notice.UpdatedAt
            });
        }

        var usedNumbers = (await db.SupportTickets.Select(item => item.Number).ToListAsync(ct)).ToHashSet();
        foreach (var ticket in pack.Tickets)
        {
            var number = ticket.Number;
            if (number <= 0 || !usedNumbers.Add(number))
            {
                number = usedNumbers.Count == 0 ? 1 : usedNumbers.Max() + 1;
                usedNumbers.Add(number);
            }

            db.SupportTickets.Add(new SupportTicket
            {
                Id = MapId(ticket.Id),
                UserId = userId,
                Number = number,
                Title = ticket.Title,
                Body = ticket.Body,
                Kind = ticket.Kind,
                Status = ticket.Status,
                Place = ticket.Place,
                CreatedAt = ticket.CreatedAt,
                UpdatedAt = ticket.UpdatedAt
            });
        }

        foreach (var reply in pack.TicketReplies)
        {
            db.SupportTicketReplies.Add(new SupportTicketReply
            {
                Id = MapId(reply.Id),
                UserId = reply.Staff ? reply.UserId : userId,
                TicketId = MapId(reply.TicketId),
                AuthorName = reply.AuthorName,
                Body = reply.Body,
                Staff = reply.Staff,
                CreatedAt = reply.CreatedAt,
                UpdatedAt = reply.UpdatedAt
            });
        }

        foreach (var file in pack.VaultFiles)
        {
            var id = MapId(file.Id);
            db.VaultFiles.Add(new VaultFile
            {
                Id = id,
                UserId = userId,
                FileName = file.FileName,
                ContentType = file.ContentType,
                Size = file.Size,
                CreatedAt = file.CreatedAt,
                UpdatedAt = file.UpdatedAt
            });
            await RestoreFileAsync(archive, $"files/vault/{file.Id:N}", PathFor(userId, id, vault: true), ct);
        }

        foreach (var diagram in pack.Diagrams)
        {
            db.Diagrams.Add(new Diagram
            {
                Id = MapId(diagram.Id),
                UserId = userId,
                Title = diagram.Title,
                Graph = diagram.Graph,
                CreatedAt = diagram.CreatedAt,
                UpdatedAt = diagram.UpdatedAt
            });
        }

        foreach (var template in pack.Templates)
        {
            db.NoteTemplates.Add(new NoteTemplate
            {
                Id = MapId(template.Id),
                UserId = userId,
                Title = template.Title,
                Summary = template.Summary,
                Category = template.Category,
                Content = template.Content,
                SearchText = template.SearchText,
                CreatedAt = template.CreatedAt,
                UpdatedAt = template.UpdatedAt
            });
        }

        foreach (var widget in pack.Widgets)
        {
            db.CustomWidgets.Add(new CustomWidget
            {
                Id = MapId(widget.Id),
                UserId = userId,
                Name = widget.Name,
                Source = widget.Source,
                Replaces = widget.Replaces,
                Enabled = widget.Enabled,
                Compiled = widget.Compiled,
                CreatedAt = widget.CreatedAt,
                UpdatedAt = widget.UpdatedAt
            });
        }

        foreach (var share in pack.Shares)
        {
            if (!map.TryGetValue(share.ItemId, out var itemId))
            {
                continue;
            }

            db.ContentShares.Add(new ContentShare
            {
                OwnerId = userId,
                Kind = share.Kind,
                ItemId = itemId,
                Role = share.Role,
                CanEdit = share.CanEdit,
                CreatedAt = share.CreatedAt
            });
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task<VaultPack> ReadAsync(string userId, CancellationToken ct)
    {
        var notes = await db.Notes.IgnoreQueryFilters().AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct);
        var noteIds = notes.Select(item => item.Id).ToList();
        var tasks = await db.Tasks.IgnoreQueryFilters().AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct);
        var taskIds = tasks.Select(item => item.Id).ToList();
        var events = await db.Events.IgnoreQueryFilters().AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct);
        var eventIds = events.Select(item => item.Id).ToList();
        var trips = await db.Trips.IgnoreQueryFilters().AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct);
        var tripIds = trips.Select(item => item.Id).ToList();
        var databases = await db.Databases.IgnoreQueryFilters().AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct);
        var databaseIds = databases.Select(item => item.Id).ToList();
        var habits = await db.Habits.AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct);
        var habitIds = habits.Select(item => item.Id).ToList();

        return new VaultPack
        {
            Version = 1,
            ExportedAt = DateTimeOffset.UtcNow,
            Folders = await db.Folders.AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct),
            Tags = await db.Tags.AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct),
            Habits = habits,
            HabitChecks = await db.HabitChecks.AsNoTracking().Where(item => habitIds.Contains(item.HabitId)).ToListAsync(ct),
            SyncedBlocks = await db.SyncedBlocks.AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct),
            Notes = notes,
            NoteBlocks = await db.NoteBlocks.IgnoreQueryFilters().AsNoTracking().Where(item => noteIds.Contains(item.NoteId)).ToListAsync(ct),
            NoteTags = await db.NoteTags.IgnoreQueryFilters().AsNoTracking().Where(item => noteIds.Contains(item.NoteId)).ToListAsync(ct),
            NoteFiles = await db.NoteFiles.IgnoreQueryFilters().AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct),
            NoteLinks = await db.NoteLinks.IgnoreQueryFilters().AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct),
            NoteRevisions = await db.NoteRevisions.IgnoreQueryFilters().AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct),
            NoteComments = await db.NoteComments.IgnoreQueryFilters().AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct),
            Tasks = tasks,
            Subtasks = await db.Subtasks.IgnoreQueryFilters().AsNoTracking().Where(item => taskIds.Contains(item.TaskId)).ToListAsync(ct),
            TaskTags = await db.TaskTags.IgnoreQueryFilters().AsNoTracking().Where(item => taskIds.Contains(item.TaskId)).ToListAsync(ct),
            TaskFiles = await db.TaskFiles.IgnoreQueryFilters().AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct),
            Events = events,
            EventTags = await db.EventTags.IgnoreQueryFilters().AsNoTracking().Where(item => eventIds.Contains(item.EventId)).ToListAsync(ct),
            Trips = trips,
            TripStops = await db.TripStops.IgnoreQueryFilters().AsNoTracking().Where(item => tripIds.Contains(item.TripId)).ToListAsync(ct),
            TripPackItems = await db.TripPackItems.IgnoreQueryFilters().AsNoTracking().Where(item => tripIds.Contains(item.TripId)).ToListAsync(ct),
            Databases = databases,
            DatabaseProperties = await db.DatabaseProperties.IgnoreQueryFilters().AsNoTracking().Where(item => databaseIds.Contains(item.DatabaseId)).ToListAsync(ct),
            DatabaseRows = await db.DatabaseRows.IgnoreQueryFilters().AsNoTracking().Where(item => databaseIds.Contains(item.DatabaseId)).ToListAsync(ct),
            DatabaseSavedViews = await db.DatabaseSavedViews.IgnoreQueryFilters().AsNoTracking().Where(item => databaseIds.Contains(item.DatabaseId)).ToListAsync(ct),
            DatabaseRowTemplates = await db.DatabaseRowTemplates.IgnoreQueryFilters().AsNoTracking().Where(item => databaseIds.Contains(item.DatabaseId)).ToListAsync(ct),
            DatabaseRowComments = await db.DatabaseRowComments.IgnoreQueryFilters().AsNoTracking().Where(item => databaseIds.Contains(item.DatabaseId)).ToListAsync(ct),
            InboxItems = await db.InboxItems.AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct),
            Tickets = await db.SupportTickets.AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct),
            TicketReplies = await db.SupportTicketReplies.AsNoTracking()
                .Where(item => db.SupportTickets.Any(ticket => ticket.Id == item.TicketId && ticket.UserId == userId))
                .ToListAsync(ct),
            VaultFiles = await db.VaultFiles.AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct),
            Diagrams = await db.Diagrams.AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct),
            Templates = await db.NoteTemplates.AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct),
            Widgets = await db.CustomWidgets.AsNoTracking().Where(item => item.UserId == userId).ToListAsync(ct),
            Shares = await db.ContentShares.AsNoTracking().Where(item => item.OwnerId == userId).ToListAsync(ct)
        };
    }

    public Task WipeAsync(string userId, CancellationToken ct = default) => ClearAsync(userId, ct);

    private async Task ClearAsync(string userId, CancellationToken ct)
    {
        var notes = await db.Notes.IgnoreQueryFilters().Where(item => item.UserId == userId).ToListAsync(ct);
        var noteIds = notes.Select(item => item.Id).ToList();
        var tasks = await db.Tasks.IgnoreQueryFilters().Where(item => item.UserId == userId).ToListAsync(ct);
        var taskIds = tasks.Select(item => item.Id).ToList();
        var events = await db.Events.IgnoreQueryFilters().Where(item => item.UserId == userId).ToListAsync(ct);
        var eventIds = events.Select(item => item.Id).ToList();
        var trips = await db.Trips.IgnoreQueryFilters().Where(item => item.UserId == userId).ToListAsync(ct);
        var tripIds = trips.Select(item => item.Id).ToList();
        var databases = await db.Databases.IgnoreQueryFilters().Where(item => item.UserId == userId).ToListAsync(ct);
        var databaseIds = databases.Select(item => item.Id).ToList();
        var habits = await db.Habits.Where(item => item.UserId == userId).ToListAsync(ct);
        var habitIds = habits.Select(item => item.Id).ToList();
        var noteFiles = await db.NoteFiles.IgnoreQueryFilters().Where(item => item.UserId == userId).ToListAsync(ct);
        var vaultFiles = await db.VaultFiles.Where(item => item.UserId == userId).ToListAsync(ct);

        db.ContentShares.RemoveRange(await db.ContentShares.Where(item => item.OwnerId == userId).ToListAsync(ct));
        db.NoteComments.RemoveRange(await db.NoteComments.Where(item => item.UserId == userId).ToListAsync(ct));
        db.NoteRevisions.RemoveRange(await db.NoteRevisions.IgnoreQueryFilters().Where(item => item.UserId == userId).ToListAsync(ct));
        db.NoteLinks.RemoveRange(await db.NoteLinks.IgnoreQueryFilters().Where(item => item.UserId == userId).ToListAsync(ct));
        db.NoteTags.RemoveRange(await db.NoteTags.IgnoreQueryFilters().Where(item => noteIds.Contains(item.NoteId)).ToListAsync(ct));
        db.NoteBlocks.RemoveRange(await db.NoteBlocks.IgnoreQueryFilters().Where(item => noteIds.Contains(item.NoteId)).ToListAsync(ct));
        db.NoteFiles.RemoveRange(noteFiles);
        db.EventTags.RemoveRange(await db.EventTags.IgnoreQueryFilters().Where(item => eventIds.Contains(item.EventId)).ToListAsync(ct));
        db.Events.RemoveRange(events);
        db.TaskTags.RemoveRange(await db.TaskTags.IgnoreQueryFilters().Where(item => taskIds.Contains(item.TaskId)).ToListAsync(ct));
        db.Subtasks.RemoveRange(await db.Subtasks.IgnoreQueryFilters().Where(item => taskIds.Contains(item.TaskId)).ToListAsync(ct));
        var taskFiles = await db.TaskFiles.IgnoreQueryFilters().Where(item => item.UserId == userId).ToListAsync(ct);
        db.TaskFiles.RemoveRange(taskFiles);
        db.Tasks.RemoveRange(tasks);
        db.TripStops.RemoveRange(await db.TripStops.IgnoreQueryFilters().Where(item => tripIds.Contains(item.TripId)).ToListAsync(ct));
        db.TripPackItems.RemoveRange(await db.TripPackItems.IgnoreQueryFilters().Where(item => tripIds.Contains(item.TripId)).ToListAsync(ct));
        db.Trips.RemoveRange(trips);
        db.DatabaseRowComments.RemoveRange(await db.DatabaseRowComments.IgnoreQueryFilters().Where(item => databaseIds.Contains(item.DatabaseId)).ToListAsync(ct));
        db.DatabaseRowTemplates.RemoveRange(await db.DatabaseRowTemplates.IgnoreQueryFilters().Where(item => databaseIds.Contains(item.DatabaseId)).ToListAsync(ct));
        db.DatabaseSavedViews.RemoveRange(await db.DatabaseSavedViews.IgnoreQueryFilters().Where(item => databaseIds.Contains(item.DatabaseId) || item.UserId == userId).ToListAsync(ct));
        db.DatabaseRows.RemoveRange(await db.DatabaseRows.IgnoreQueryFilters().Where(item => databaseIds.Contains(item.DatabaseId)).ToListAsync(ct));
        db.DatabaseProperties.RemoveRange(await db.DatabaseProperties.IgnoreQueryFilters().Where(item => databaseIds.Contains(item.DatabaseId)).ToListAsync(ct));
        db.Databases.RemoveRange(databases);
        db.Notes.RemoveRange(notes);
        db.HabitChecks.RemoveRange(await db.HabitChecks.Where(item => habitIds.Contains(item.HabitId)).ToListAsync(ct));
        db.Habits.RemoveRange(habits);
        db.Folders.RemoveRange(await db.Folders.Where(item => item.UserId == userId).ToListAsync(ct));
        db.Tags.RemoveRange(await db.Tags.Where(item => item.UserId == userId).ToListAsync(ct));
        db.SyncedBlocks.RemoveRange(await db.SyncedBlocks.Where(item => item.UserId == userId).ToListAsync(ct));
        db.Diagrams.RemoveRange(await db.Diagrams.Where(item => item.UserId == userId).ToListAsync(ct));
        db.NoteTemplates.RemoveRange(await db.NoteTemplates.Where(item => item.UserId == userId).ToListAsync(ct));
        db.CustomWidgets.RemoveRange(await db.CustomWidgets.Where(item => item.UserId == userId).ToListAsync(ct));
        db.VaultFiles.RemoveRange(vaultFiles);
        db.ReminderNotices.RemoveRange(await db.ReminderNotices.Where(item => item.UserId == userId).ToListAsync(ct));
        db.InboxItems.RemoveRange(await db.InboxItems.Where(item => item.UserId == userId).ToListAsync(ct));
        var ticketIds = await db.SupportTickets.Where(item => item.UserId == userId).Select(item => item.Id).ToListAsync(ct);
        db.SupportTicketReplies.RemoveRange(await db.SupportTicketReplies.Where(item => ticketIds.Contains(item.TicketId) || item.UserId == userId).ToListAsync(ct));
        db.SupportTickets.RemoveRange(await db.SupportTickets.Where(item => item.UserId == userId).ToListAsync(ct));
        await db.SaveChangesAsync(ct);

        foreach (var file in noteFiles)
        {
            TryDelete(PathFor(userId, file.Id, vault: false));
        }

        foreach (var file in vaultFiles)
        {
            TryDelete(PathFor(userId, file.Id, vault: true));
        }

        foreach (var file in taskFiles)
        {
            TryDelete(TaskPath(userId, file.Id));
        }
    }

    private async Task CopyFileAsync(ZipArchive zip, string name, string path, CancellationToken ct)
    {
        if (!File.Exists(path))
        {
            return;
        }

        var entry = zip.CreateEntry(name);
        await using var output = entry.Open();
        await using var input = File.OpenRead(path);
        await input.CopyToAsync(output, ct);
    }

    private async Task RestoreFileAsync(ZipArchive zip, string name, string path, CancellationToken ct)
    {
        var entry = zip.GetEntry(name);
        if (entry is null)
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var input = entry.Open();
        await using var output = File.Create(path);
        await input.CopyToAsync(output, ct);
    }

    private string PathFor(string userId, Guid fileId, bool vault)
    {
        var safeUser = string.Concat(userId.Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_'));
        var name = vault ? "db-" + fileId.ToString("N") : fileId.ToString("N");
        var root = config["Storage:FilesRoot"];
        var folder = string.IsNullOrWhiteSpace(root)
            ? Path.Combine(env.ContentRootPath, "App_Data", "files")
            : root;
        return Path.Combine(folder, safeUser, name);
    }

    private string TaskPath(string userId, Guid fileId)
    {
        var safeUser = string.Concat(userId.Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_'));
        var root = config["Storage:FilesRoot"];
        var folder = string.IsNullOrWhiteSpace(root)
            ? Path.Combine(env.ContentRootPath, "App_Data", "files")
            : root;
        return Path.Combine(folder, safeUser, "task-" + fileId.ToString("N"));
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

    private sealed class VaultPack
    {
        public int Version { get; set; }
        public DateTimeOffset ExportedAt { get; set; }
        public List<Folder> Folders { get; set; } = [];
        public List<Tag> Tags { get; set; } = [];
        public List<Habit> Habits { get; set; } = [];
        public List<HabitCheck> HabitChecks { get; set; } = [];
        public List<SyncedBlock> SyncedBlocks { get; set; } = [];
        public List<Note> Notes { get; set; } = [];
        public List<NoteBlock> NoteBlocks { get; set; } = [];
        public List<NoteTag> NoteTags { get; set; } = [];
        public List<NoteFile> NoteFiles { get; set; } = [];
        public List<NoteLink> NoteLinks { get; set; } = [];
        public List<NoteRevision> NoteRevisions { get; set; } = [];
        public List<NoteComment> NoteComments { get; set; } = [];
        public List<PlannerTask> Tasks { get; set; } = [];
        public List<Subtask> Subtasks { get; set; } = [];
        public List<TaskTag> TaskTags { get; set; } = [];
        public List<TaskFile> TaskFiles { get; set; } = [];
        public List<CalendarEvent> Events { get; set; } = [];
        public List<EventTag> EventTags { get; set; } = [];
        public List<Trip> Trips { get; set; } = [];
        public List<TripStop> TripStops { get; set; } = [];
        public List<TripPackItem> TripPackItems { get; set; } = [];
        public List<VaultDatabase> Databases { get; set; } = [];
        public List<DatabaseProperty> DatabaseProperties { get; set; } = [];
        public List<DatabaseRow> DatabaseRows { get; set; } = [];
        public List<DatabaseSavedView> DatabaseSavedViews { get; set; } = [];
        public List<DatabaseRowTemplate> DatabaseRowTemplates { get; set; } = [];
        public List<DatabaseRowComment> DatabaseRowComments { get; set; } = [];
        public List<InboxItem> InboxItems { get; set; } = [];
        public List<SupportTicket> Tickets { get; set; } = [];
        public List<SupportTicketReply> TicketReplies { get; set; } = [];
        public List<VaultFile> VaultFiles { get; set; } = [];
        public List<Diagram> Diagrams { get; set; } = [];
        public List<NoteTemplate> Templates { get; set; } = [];
        public List<CustomWidget> Widgets { get; set; } = [];
        public List<ContentShare> Shares { get; set; } = [];
    }
}
