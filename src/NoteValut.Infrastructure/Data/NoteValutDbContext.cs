using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using NoteValut.Application.Common;
using NoteValut.Domain.Entities;
using NoteValut.Infrastructure.Identity;

namespace NoteValut.Infrastructure.Data;

public class NoteValutDbContext(DbContextOptions<NoteValutDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Folder> Folders => Set<Folder>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<PlannerTask> Tasks => Set<PlannerTask>();
    public DbSet<Subtask> Subtasks => Set<Subtask>();
    public DbSet<TaskTag> TaskTags => Set<TaskTag>();
    public DbSet<Habit> Habits => Set<Habit>();
    public DbSet<HabitCheck> HabitChecks => Set<HabitCheck>();
    public DbSet<CalendarEvent> Events => Set<CalendarEvent>();
    public DbSet<EventTag> EventTags => Set<EventTag>();
    public DbSet<Note> Notes => Set<Note>();
    public DbSet<NoteBlock> NoteBlocks => Set<NoteBlock>();
    public DbSet<NoteTag> NoteTags => Set<NoteTag>();
    public DbSet<NoteFile> NoteFiles => Set<NoteFile>();
    public DbSet<Diagram> Diagrams => Set<Diagram>();
    public DbSet<NoteTemplate> NoteTemplates => Set<NoteTemplate>();
    public DbSet<CustomWidget> CustomWidgets => Set<CustomWidget>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<GoogleCalendarConnection> GoogleCalendarConnections => Set<GoogleCalendarConnection>();
    public DbSet<JiraConnection> JiraConnections => Set<JiraConnection>();
    public DbSet<ClockifyConnection> ClockifyConnections => Set<ClockifyConnection>();
    public DbSet<ClockifyTimeLog> ClockifyTimeLogs => Set<ClockifyTimeLog>();
    public DbSet<AiConnection> AiConnections => Set<AiConnection>();
    public DbSet<ReminderNotice> ReminderNotices => Set<ReminderNotice>();
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<TripStop> TripStops => Set<TripStop>();
    public DbSet<TripPackItem> TripPackItems => Set<TripPackItem>();
    public DbSet<NoteLink> NoteLinks => Set<NoteLink>();
    public DbSet<NoteRevision> NoteRevisions => Set<NoteRevision>();
    public DbSet<VaultDatabase> Databases => Set<VaultDatabase>();
    public DbSet<DatabaseProperty> DatabaseProperties => Set<DatabaseProperty>();
    public DbSet<DatabaseRow> DatabaseRows => Set<DatabaseRow>();
    public DbSet<NoteComment> NoteComments => Set<NoteComment>();
    public DbSet<DatabaseSavedView> DatabaseSavedViews => Set<DatabaseSavedView>();
    public DbSet<DatabaseRowTemplate> DatabaseRowTemplates => Set<DatabaseRowTemplate>();
    public DbSet<DatabaseRowComment> DatabaseRowComments => Set<DatabaseRowComment>();
    public DbSet<InboxItem> InboxItems => Set<InboxItem>();
    public DbSet<TaskFile> TaskFiles => Set<TaskFile>();
    public DbSet<SyncedBlock> SyncedBlocks => Set<SyncedBlock>();
    public DbSet<VaultFile> VaultFiles => Set<VaultFile>();
    public DbSet<RolePageGrant> RolePageGrants => Set<RolePageGrant>();
    public DbSet<ContentShare> ContentShares => Set<ContentShare>();
    public DbSet<AccountInvite> AccountInvites => Set<AccountInvite>();
    public DbSet<SupportTicket> SupportTickets => Set<SupportTicket>();
    public DbSet<SupportTicketReply> SupportTicketReplies => Set<SupportTicketReply>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        if (Database.IsNpgsql())
        {
            configurationBuilder.Properties<DateTimeOffset>()
                .HaveConversion<DateTimeOffsetUtcConverter>();
        }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(e =>
        {
            e.Property(x => x.TimeZoneId).HasMaxLength(80);
            e.Property(x => x.WorkdayStart).HasMaxLength(5);
            e.Property(x => x.WorkdayEnd).HasMaxLength(5);
            e.Property(x => x.Focus).HasMaxLength(16);
            e.Property(x => x.Language).HasMaxLength(8);
            e.Property(x => x.Theme).HasMaxLength(8);
            e.Property(x => x.JobTitle).HasMaxLength(80);
            e.Property(x => x.Bio).HasMaxLength(280);
            e.Property(x => x.City).HasMaxLength(80);
            e.Property(x => x.ClockFormat).HasMaxLength(4);
        });

        builder.Entity<PlannerTask>().HasQueryFilter(task => task.DeletedAt == null);
        builder.Entity<CalendarEvent>().HasQueryFilter(item => item.DeletedAt == null);
        builder.Entity<Note>().HasQueryFilter(note => note.DeletedAt == null);
        builder.Entity<NoteBlock>().HasQueryFilter(block => block.Note!.DeletedAt == null);
        builder.Entity<NoteFile>().HasQueryFilter(file => file.Note!.DeletedAt == null);
        builder.Entity<NoteTag>().HasQueryFilter(link => link.Note!.DeletedAt == null);
        builder.Entity<Subtask>().HasQueryFilter(item => item.Task!.DeletedAt == null);
        builder.Entity<TaskTag>().HasQueryFilter(link => link.Task!.DeletedAt == null);
        builder.Entity<TaskFile>().HasQueryFilter(file => file.Task!.DeletedAt == null);
        builder.Entity<EventTag>().HasQueryFilter(link => link.Event!.DeletedAt == null);
        builder.Entity<Trip>().HasQueryFilter(trip => trip.DeletedAt == null);
        builder.Entity<TripStop>().HasQueryFilter(stop => stop.Trip!.DeletedAt == null);
        builder.Entity<TripPackItem>().HasQueryFilter(item => item.Trip!.DeletedAt == null);
        builder.Entity<NoteLink>().HasQueryFilter(link => link.Source!.DeletedAt == null && link.Target!.DeletedAt == null);
        builder.Entity<NoteRevision>().HasQueryFilter(revision => revision.Note!.DeletedAt == null);
        builder.Entity<VaultDatabase>().HasQueryFilter(item => item.DeletedAt == null);
        builder.Entity<DatabaseProperty>().HasQueryFilter(item => item.Database!.DeletedAt == null);
        builder.Entity<DatabaseRow>().HasQueryFilter(item => item.Database!.DeletedAt == null);
        builder.Entity<DatabaseSavedView>().HasQueryFilter(item => item.Database!.DeletedAt == null);
        builder.Entity<DatabaseRowTemplate>().HasQueryFilter(item => item.Database!.DeletedAt == null);
        builder.Entity<DatabaseRowComment>().HasQueryFilter(item => item.Row!.Database!.DeletedAt == null);
        builder.Entity<NoteComment>().HasQueryFilter(comment => comment.Note!.DeletedAt == null);

        builder.Entity<Folder>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.Name });
            e.HasOne(x => x.Parent).WithMany(x => x.Children).HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Tag>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.Name }).IsUnique();
        });

        builder.Entity<RolePageGrant>(e =>
        {
            e.HasKey(x => new { x.Role, x.PageId });
            e.Property(x => x.Role).HasMaxLength(32);
            e.Property(x => x.PageId).HasMaxLength(32);
        });

        builder.Entity<ContentShare>(e =>
        {
            e.HasIndex(x => new { x.Kind, x.ItemId, x.Role }).IsUnique();
            e.HasIndex(x => new { x.OwnerId, x.Kind });
            e.Property(x => x.OwnerId).HasMaxLength(64);
            e.Property(x => x.Kind).HasMaxLength(16);
            e.Property(x => x.Role).HasMaxLength(32);
        });

        builder.Entity<AccountInvite>(e =>
        {
            e.HasIndex(x => x.Token).IsUnique();
            e.HasIndex(x => x.Email);
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.Token).HasMaxLength(64);
            e.Property(x => x.Role).HasMaxLength(32);
            e.Property(x => x.InvitedBy).HasMaxLength(64);
        });

        builder.Entity<PlannerTask>(e =>
        {
            e.ToTable("Tasks");
            e.HasIndex(x => new { x.UserId, x.Status, x.DueDate });
            e.HasIndex(x => new { x.UserId, x.DeletedAt });
            e.HasMany(x => x.Subtasks).WithOne(x => x.Task).HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Files).WithOne(x => x.Task).HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Note).WithMany().HasForeignKey(x => x.NoteId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Habit).WithMany().HasForeignKey(x => x.HabitId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<TaskTag>(e =>
        {
            e.HasKey(x => new { x.TaskId, x.TagId });
            e.HasOne(x => x.Task).WithMany(x => x.TaskTags).HasForeignKey(x => x.TaskId);
            e.HasOne(x => x.Tag).WithMany(x => x.TaskTags).HasForeignKey(x => x.TagId);
        });

        builder.Entity<NoteTag>(e =>
        {
            e.HasKey(x => new { x.NoteId, x.TagId });
            e.HasOne(x => x.Note).WithMany(x => x.NoteTags).HasForeignKey(x => x.NoteId);
            e.HasOne(x => x.Tag).WithMany(x => x.NoteTags).HasForeignKey(x => x.TagId);
        });

        builder.Entity<EventTag>(e =>
        {
            e.HasKey(x => new { x.EventId, x.TagId });
            e.HasOne(x => x.Event).WithMany(x => x.EventTags).HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Tag).WithMany(x => x.EventTags).HasForeignKey(x => x.TagId);
        });

        builder.Entity<HabitCheck>(e =>
        {
            e.HasIndex(x => new { x.HabitId, x.Date }).IsUnique();
        });

        builder.Entity<CalendarEvent>(e =>
        {
            e.ToTable("Events");
            e.HasIndex(x => new { x.UserId, x.Start, x.End });
            e.HasIndex(x => new { x.UserId, x.DeletedAt });
            e.HasOne(x => x.Task).WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Note).WithMany().HasForeignKey(x => x.NoteId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<Note>(e =>
        {
            e.HasIndex(x => x.ParentId);
            e.HasIndex(x => new { x.UserId, x.FolderId });
            e.HasIndex(x => new { x.UserId, x.DeletedAt });
            e.HasIndex(x => new { x.UserId, x.PinnedAt });
            e.HasIndex(x => new { x.UserId, x.LockedAt });
            e.HasIndex(x => new { x.UserId, x.DailyOn }).IsUnique();
            e.Property(x => x.SearchText).HasMaxLength(120_000);
            e.Property(x => x.ShareToken).HasMaxLength(64);
            e.HasIndex(x => x.ShareToken).IsUnique();
            e.HasOne(x => x.Parent).WithMany(x => x.Children).HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Icon).HasMaxLength(48);
            e.Property(x => x.Cover).HasMaxLength(48);
        });

        builder.Entity<NoteLink>(e =>
        {
            e.HasIndex(x => new { x.SourceId, x.TargetId }).IsUnique();
            e.HasIndex(x => x.TargetId);
            e.Property(x => x.Label).HasMaxLength(200);
            e.HasOne(x => x.Source).WithMany(x => x.OutgoingLinks).HasForeignKey(x => x.SourceId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Target).WithMany(x => x.IncomingLinks).HasForeignKey(x => x.TargetId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<NoteRevision>(e =>
        {
            e.HasIndex(x => new { x.NoteId, x.CreatedAt });
            e.Property(x => x.Title).HasMaxLength(200);
            e.HasOne(x => x.Note).WithMany(x => x.Revisions).HasForeignKey(x => x.NoteId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<VaultDatabase>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.DeletedAt });
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.View).HasMaxLength(16);
            e.Property(x => x.Filter).HasMaxLength(120);
            e.Property(x => x.SortKey).HasMaxLength(40);
            e.Property(x => x.ActionsJson).HasMaxLength(4000);
            e.Property(x => x.AutomationsJson).HasMaxLength(8000);
            e.Property(x => x.ChartGroup).HasMaxLength(40);
            e.Property(x => x.FormToken).HasMaxLength(64);
            e.HasIndex(x => x.FormToken).IsUnique();
            e.HasMany(x => x.Properties).WithOne(x => x.Database).HasForeignKey(x => x.DatabaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Rows).WithOne(x => x.Database).HasForeignKey(x => x.DatabaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.SavedViews).WithOne(x => x.Database).HasForeignKey(x => x.DatabaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Templates).WithOne(x => x.Database).HasForeignKey(x => x.DatabaseId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<NoteComment>(e =>
        {
            e.HasIndex(x => new { x.NoteId, x.BlockId });
            e.Property(x => x.BlockId).HasMaxLength(40);
            e.Property(x => x.Body).HasMaxLength(500);
            e.Property(x => x.AuthorId).HasMaxLength(450);
            e.Property(x => x.AuthorName).HasMaxLength(80);
            e.HasOne(x => x.Note).WithMany(x => x.Comments).HasForeignKey(x => x.NoteId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<DatabaseSavedView>(e =>
        {
            e.HasIndex(x => new { x.DatabaseId, x.UserId, x.Name });
            e.Property(x => x.Name).HasMaxLength(40);
            e.Property(x => x.View).HasMaxLength(16);
            e.Property(x => x.Filter).HasMaxLength(120);
            e.Property(x => x.SortKey).HasMaxLength(40);
        });

        builder.Entity<DatabaseRowTemplate>(e =>
        {
            e.HasIndex(x => x.DatabaseId);
            e.Property(x => x.Name).HasMaxLength(40);
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.ValuesJson).HasMaxLength(16000);
            e.Property(x => x.Content).HasMaxLength(20_000);
        });

        builder.Entity<DatabaseRowComment>(e =>
        {
            e.HasIndex(x => new { x.RowId, x.CreatedAt });
            e.Property(x => x.AuthorId).HasMaxLength(450);
            e.Property(x => x.AuthorName).HasMaxLength(80);
            e.Property(x => x.Body).HasMaxLength(500);
            e.HasOne(x => x.Row).WithMany(x => x.Comments).HasForeignKey(x => x.RowId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<TaskFile>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.TaskId });
            e.Property(x => x.FileName).HasMaxLength(180);
            e.Property(x => x.ContentType).HasMaxLength(120);
        });

        builder.Entity<InboxItem>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.ReadAt, x.CreatedAt });
            e.Property(x => x.Kind).HasMaxLength(16);
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Body).HasMaxLength(280);
            e.Property(x => x.Href).HasMaxLength(240);
        });

        builder.Entity<SyncedBlock>(e =>
        {
            e.HasIndex(x => x.UserId);
            e.Property(x => x.Content).HasMaxLength(20_000);
        });

        builder.Entity<VaultFile>(e =>
        {
            e.HasIndex(x => x.UserId);
            e.Property(x => x.FileName).HasMaxLength(180);
            e.Property(x => x.ContentType).HasMaxLength(120);
        });

        builder.Entity<DatabaseProperty>(e =>
        {
            e.HasIndex(x => new { x.DatabaseId, x.SortOrder });
            e.Property(x => x.Name).HasMaxLength(40);
            e.Property(x => x.Kind).HasMaxLength(16);
            e.Property(x => x.Options).HasMaxLength(800);
        });

        builder.Entity<DatabaseRow>(e =>
        {
            e.HasIndex(x => new { x.DatabaseId, x.SortOrder });
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.ValuesJson).HasMaxLength(16000);
            e.Property(x => x.Content).HasMaxLength(20_000);
        });

        builder.Entity<NoteBlock>(e =>
        {
            e.HasIndex(x => new { x.NoteId, x.SortOrder });
        });

        builder.Entity<Diagram>(e =>
        {
            e.HasIndex(x => x.UserId);
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Graph).HasMaxLength(800_000);
        });

        builder.Entity<NoteTemplate>(e =>
        {
            e.HasIndex(x => x.UserId);
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Summary).HasMaxLength(240);
            e.Property(x => x.Category).HasMaxLength(16);
            e.Property(x => x.Content).HasMaxLength(100_000);
            e.Property(x => x.SearchText).HasMaxLength(120_000);
        });

        builder.Entity<CustomWidget>(e =>
        {
            e.HasIndex(x => x.UserId);
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Source).HasMaxLength(20_000);
            e.Property(x => x.Replaces).HasMaxLength(16);
        });

        builder.Entity<NoteFile>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.NoteId });
            e.Property(x => x.FileName).HasMaxLength(180);
            e.Property(x => x.ContentType).HasMaxLength(120);
            e.Property(x => x.Kind).HasMaxLength(16);
            e.HasOne(x => x.Note).WithMany(x => x.Files).HasForeignKey(x => x.NoteId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<RefreshToken>(e =>
        {
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => new { x.UserId, x.ExpiresAtUtc });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.TokenHash).HasMaxLength(64);
        });

        builder.Entity<GoogleCalendarConnection>(e =>
        {
            e.HasIndex(x => x.UserId).IsUnique();
            e.Property(x => x.ClientId).HasMaxLength(200);
            e.Property(x => x.ProtectedClientSecret).HasMaxLength(2000);
            e.Property(x => x.ProtectedRefreshToken).HasMaxLength(4000);
            e.Property(x => x.ProtectedAccessToken).HasMaxLength(4000);
            e.Property(x => x.AccountEmail).HasMaxLength(200);
            e.Property(x => x.CalendarIds).HasMaxLength(2000);
            e.Property(x => x.LastError).HasMaxLength(400);
        });

        builder.Entity<JiraConnection>(e =>
        {
            e.HasIndex(x => x.UserId).IsUnique();
            e.Property(x => x.SiteUrl).HasMaxLength(200);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.ProtectedApiToken).HasMaxLength(4000);
            e.Property(x => x.DisplayName).HasMaxLength(200);
            e.Property(x => x.AccountId).HasMaxLength(128);
            e.Property(x => x.ProjectKey).HasMaxLength(24);
            e.Property(x => x.LastError).HasMaxLength(400);
        });

        builder.Entity<ClockifyConnection>(e =>
        {
            e.HasIndex(x => x.UserId).IsUnique();
            e.Property(x => x.ProtectedApiKey).HasMaxLength(4000);
            e.Property(x => x.ClockifyUserId).HasMaxLength(64);
            e.Property(x => x.DisplayName).HasMaxLength(200);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.WorkspaceId).HasMaxLength(64);
            e.Property(x => x.WorkspaceName).HasMaxLength(200);
            e.Property(x => x.ProjectId).HasMaxLength(64);
            e.Property(x => x.ProjectName).HasMaxLength(200);
            e.Property(x => x.LastError).HasMaxLength(400);
            e.Property(x => x.RunningEntryId).HasMaxLength(64);
        });

        builder.Entity<ClockifyTimeLog>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.TaskId, x.StartedAt });
            e.Property(x => x.ClockifyEntryId).HasMaxLength(64);
        });

        builder.Entity<ReminderNotice>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.ReadAt, x.CreatedAt });
            e.Property(x => x.Kind).HasMaxLength(16);
            e.Property(x => x.Title).HasMaxLength(200);
        });

        builder.Entity<Trip>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.StartDate });
            e.HasIndex(x => new { x.UserId, x.DeletedAt });
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Destination).HasMaxLength(80);
            e.Property(x => x.Summary).HasMaxLength(4000);
            e.HasMany(x => x.Stops).WithOne(x => x.Trip).HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.PackItems).WithOne(x => x.Trip).HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<TripStop>(e =>
        {
            e.HasIndex(x => new { x.TripId, x.Date, x.SortOrder });
            e.Property(x => x.Place).HasMaxLength(120);
            e.Property(x => x.Detail).HasMaxLength(400);
        });

        builder.Entity<TripPackItem>(e =>
        {
            e.HasIndex(x => new { x.TripId, x.SortOrder });
            e.Property(x => x.Label).HasMaxLength(80);
        });

        builder.Entity<AiConnection>(e =>
        {
            e.HasIndex(x => x.UserId).IsUnique();
            e.Property(x => x.BaseUrl).HasMaxLength(200);
            e.Property(x => x.Model).HasMaxLength(80);
            e.Property(x => x.ProtectedApiKey).HasMaxLength(4000);
            e.Property(x => x.LastError).HasMaxLength(400);
        });

        builder.Entity<SupportTicket>(e =>
        {
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.Number).IsUnique();
            e.HasIndex(x => x.Status);
            e.Property(x => x.Title).HasMaxLength(160);
            e.Property(x => x.Body).HasMaxLength(4000);
            e.Property(x => x.Kind).HasMaxLength(16);
            e.Property(x => x.Status).HasMaxLength(16);
            e.Property(x => x.Place).HasMaxLength(200);
            e.HasMany(x => x.Replies).WithOne().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SupportTicketReply>(e =>
        {
            e.HasIndex(x => x.TicketId);
            e.Property(x => x.AuthorName).HasMaxLength(80);
            e.Property(x => x.Body).HasMaxLength(4000);
        });
    }

    public override int SaveChanges()
    {
        StampSearchText();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        StampSearchText();
        return base.SaveChangesAsync(cancellationToken);
    }

    private sealed class DateTimeOffsetUtcConverter : ValueConverter<DateTimeOffset, DateTimeOffset>
    {
        public DateTimeOffsetUtcConverter()
            : base(value => value.ToUniversalTime(), value => value)
        {
        }
    }

    private void StampSearchText()
    {
        foreach (var entry in ChangeTracker.Entries<Note>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Entity.SearchText = SearchIndex.ForNote(entry.Entity.Title, entry.Entity.Content);
            }
        }

        foreach (var entry in ChangeTracker.Entries<NoteTemplate>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Entity.SearchText = SearchIndex.ForTemplate(entry.Entity.Title, entry.Entity.Summary, entry.Entity.Content);
            }
        }
    }
}
