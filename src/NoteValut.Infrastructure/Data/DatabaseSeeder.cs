using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NoteValut.Application.Common;
using NoteValut.Domain.Entities;
using NoteValut.Domain.Enums;
using NoteValut.Infrastructure.Identity;

namespace NoteValut.Infrastructure.Data;

public static class DatabaseSeeder
{
    public const string DemoEmail = "hannah.h@example.com";
    public const string DemoPassword = "NoteValut1!";

    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NoteValutDbContext>();
        await db.Database.MigrateAsync();
        await BackfillSearchTextAsync(db);

        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var roleName in VaultRoles.All)
        {
            if (!await roles.RoleExistsAsync(roleName))
            {
                var createdRole = await roles.CreateAsync(new IdentityRole(roleName));
                if (!createdRole.Succeeded)
                {
                    throw new InvalidOperationException(string.Join("; ", createdRole.Errors.Select(e => e.Description)));
                }
            }
        }

        var access = scope.ServiceProvider.GetRequiredService<NoteValut.Application.Abstractions.IPageAccessService>();
        await access.EnsureDefaultsAsync();

        var demo = await users.FindByEmailAsync(DemoEmail);
        if (demo is null)
        {
            demo = new ApplicationUser
            {
                UserName = DemoEmail,
                Email = DemoEmail,
                EmailConfirmed = true,
                DisplayName = "Demo",
                OnboardingCompleted = true,
                TimeZoneId = "Europe/Bratislava",
                WeekStartsOn = 1,
                WorkdayStart = "09:00",
                WorkdayEnd = "17:00",
                Focus = "mixed",
                Language = "en",
                Theme = "dark",
                JobTitle = "Vault keeper",
                Bio = "Keeps notes, plans, and the week's loose ends in one vault.",
                City = "Bratislava",
                ClockFormat = "24h"
            };
            var created = await users.CreateAsync(demo, DemoPassword);
            if (!created.Succeeded)
            {
                throw new InvalidOperationException(string.Join("; ", created.Errors.Select(e => e.Description)));
            }
        }
        else
        {
            demo.EmailConfirmed = true;
            demo.DisplayName = "Demo";
            demo.OnboardingCompleted = true;
            if (string.IsNullOrWhiteSpace(demo.JobTitle)) demo.JobTitle = "Vault keeper";
            if (string.IsNullOrWhiteSpace(demo.Bio)) demo.Bio = "Keeps notes, plans, and the week's loose ends in one vault.";
            if (string.IsNullOrWhiteSpace(demo.City)) demo.City = "Bratislava";
            if (string.IsNullOrWhiteSpace(demo.ClockFormat)) demo.ClockFormat = "24h";
            await users.SetLockoutEndDateAsync(demo, null);
            await users.ResetAccessFailedCountAsync(demo);
            if (!await users.CheckPasswordAsync(demo, DemoPassword))
            {
                var token = await users.GeneratePasswordResetTokenAsync(demo);
                var reset = await users.ResetPasswordAsync(demo, token, DemoPassword);
                if (!reset.Succeeded)
                {
                    throw new InvalidOperationException(string.Join("; ", reset.Errors.Select(e => e.Description)));
                }
            }

            await users.UpdateAsync(demo);
        }

        await EnsureUserRoleAsync(users, demo);
        if (!await users.IsInRoleAsync(demo, VaultRoles.SuperAdmin))
        {
            var assigned = await users.AddToRoleAsync(demo, VaultRoles.SuperAdmin);
            if (!assigned.Succeeded)
            {
                throw new InvalidOperationException(string.Join("; ", assigned.Errors.Select(e => e.Description)));
            }
        }

        if (!await db.Tasks.AnyAsync(t => t.UserId == demo.Id))
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));

            db.Tasks.AddRange(
                new PlannerTask { UserId = demo.Id, Title = "Review week's notes", DueDate = today, Priority = TaskPriority.High, Status = WorkStatus.Todo },
                new PlannerTask { UserId = demo.Id, Title = "Draft Friday recap", DueDate = today.AddDays(2), Priority = TaskPriority.Medium, Status = WorkStatus.InProgress },
                new PlannerTask { UserId = demo.Id, Title = "File receipts", DueDate = today.AddDays(-1), Priority = TaskPriority.Low, Status = WorkStatus.Done }
            );

            var startMorning = new DateTimeOffset(monday.ToDateTime(new TimeOnly(9, 30)), DateTimeOffset.Now.Offset);
            db.Events.AddRange(
                new CalendarEvent
                {
                    UserId = demo.Id,
                    Title = "Week kickoff",
                    Start = startMorning,
                    End = startMorning.AddHours(1),
                    Description = "Plan the week"
                },
                new CalendarEvent
                {
                    UserId = demo.Id,
                    Title = "Focus block",
                    Start = new DateTimeOffset(today.ToDateTime(new TimeOnly(14, 0)), DateTimeOffset.Now.Offset),
                    End = new DateTimeOffset(today.ToDateTime(new TimeOnly(16, 0)), DateTimeOffset.Now.Offset)
                }
            );

            await db.SaveChangesAsync();
        }

        if (!await db.Notes.AnyAsync(n => n.UserId == demo.Id))
        {
            await SeedWorkspaceAsync(db, demo.Id);
        }

        await RefreshDemoCalendarAsync(db, demo.Id);

        foreach (var user in await users.Users.ToListAsync())
        {
            await EnsureUserRoleAsync(users, user);
            if (user.EmailConfirmed)
            {
                await EnsureStarterWorkspaceAsync(db, user.Id);
            }
        }
    }

    public static async Task EnsureUserRoleAsync(UserManager<ApplicationUser> users, ApplicationUser user)
    {
        if (!await users.IsInRoleAsync(user, VaultRoles.User))
        {
            var assigned = await users.AddToRoleAsync(user, VaultRoles.User);
            if (!assigned.Succeeded)
            {
                throw new InvalidOperationException(string.Join("; ", assigned.Errors.Select(e => e.Description)));
            }
        }
    }

    public static async Task EnsureStarterWorkspaceAsync(NoteValutDbContext db, string userId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return;
        }

        var hasContent = await db.Notes.AnyAsync(n => n.UserId == userId, ct)
            || await db.Tasks.AnyAsync(t => t.UserId == userId, ct)
            || await db.Events.AnyAsync(e => e.UserId == userId, ct)
            || await db.Habits.AnyAsync(h => h.UserId == userId, ct)
            || await db.Folders.AnyAsync(f => f.UserId == userId, ct);
        if (hasContent)
        {
            return;
        }

        await SeedWorkspaceAsync(db, userId);
        await RefreshDemoCalendarAsync(db, userId);
    }

    private static async Task SeedWorkspaceAsync(NoteValutDbContext db, string userId)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var work = new Folder { UserId = userId, Name = "Work", Kind = FolderKind.Mixed };
        var personal = new Folder { UserId = userId, Name = "Personal", Kind = FolderKind.Mixed };
        db.Folders.AddRange(work, personal);

        var tagWork = new Tag { UserId = userId, Name = "Work", Color = "#5b8def" };
        var tagHealth = new Tag { UserId = userId, Name = "Health", Color = "#3dba7a" };
        db.Tags.AddRange(tagWork, tagHealth);

        db.Habits.Add(new Habit
        {
            UserId = userId,
            Title = "Pushups ×100",
            Recurrence = RecurrenceKind.Daily,
            Priority = TaskPriority.Medium
        });

        var review = new PlannerTask
        {
            UserId = userId,
            Title = "Review Mark's pull request",
            DueDate = today,
            Priority = TaskPriority.High,
            Status = WorkStatus.InProgress,
            FolderId = work.Id
        };
        review.TaskTags.Add(new TaskTag { Tag = tagWork, Task = review });

        var reply = new PlannerTask
        {
            UserId = userId,
            Title = "Reply to Anna about the kickoff",
            DueDate = today,
            Priority = TaskPriority.Medium,
            Status = WorkStatus.Todo,
            FolderId = work.Id
        };
        reply.TaskTags.Add(new TaskTag { Tag = tagWork, Task = reply });

        var recap = new PlannerTask
        {
            UserId = userId,
            Title = "Draft Friday recap",
            DueDate = today.AddDays(2),
            Priority = TaskPriority.Medium,
            Status = WorkStatus.InProgress,
            FolderId = work.Id
        };
        recap.TaskTags.Add(new TaskTag { Tag = tagWork, Task = recap });

        db.Tasks.AddRange(review, reply);
        var existingTasks = await db.Tasks.Where(task => task.UserId == userId).Select(task => task.Title).ToListAsync();
        if (!existingTasks.Contains("Draft Friday recap"))
        {
            db.Tasks.Add(recap);
        }

        var kickoff = Span(today.AddDays(1), 9, 30, 1);
        var existingEvents = await db.Events.Where(item => item.UserId == userId).Select(item => item.Title).ToListAsync();
        if (!existingEvents.Contains("Dinner with Pete"))
        {
            db.Events.Add(new CalendarEvent
            {
                UserId = userId,
                Title = "Dinner with Pete",
                Start = new DateTimeOffset(today.ToDateTime(new TimeOnly(19, 0)), DateTimeOffset.Now.Offset),
                End = new DateTimeOffset(today.ToDateTime(new TimeOnly(21, 0)), DateTimeOffset.Now.Offset)
            });
        }

        if (!existingEvents.Contains("Design review · Anna"))
        {
            db.Events.Add(new CalendarEvent
            {
                UserId = userId,
                Title = "Design review · Anna",
                Start = new DateTimeOffset(today.ToDateTime(new TimeOnly(10, 0)), DateTimeOffset.Now.Offset),
                End = new DateTimeOffset(today.ToDateTime(new TimeOnly(11, 0)), DateTimeOffset.Now.Offset)
            });
        }

        if (!existingEvents.Contains("Week kickoff"))
        {
            db.Events.Add(new CalendarEvent
            {
                UserId = userId,
                Title = "Week kickoff",
                Start = kickoff.Start,
                End = kickoff.End,
                Description = "Plan the week"
            });
        }

        db.Notes.AddRange(
            Page(userId, work.Id, "Product launch plan",
                Heading("Launch week"),
                Para("Ship the vault, then walk the first customers through Today."),
                Check("Write the announcement", true),
                Check("Prep the demo workspace", false)),
            Page(userId, personal.Id, "Weekend in Lisbon",
                Heading("Saturday"),
                Para("Tram 28 before the crowds, then pasteis in Belém."),
                Bullet("Miradouro at sunset")),
            Page(userId, null, "App ideas",
                Para("A daily page that gathers notes, tasks, and events the way a paper planner would."),
                Bullet("Slash commands later"),
                Bullet("Nested pages")),
            Page(userId, work.Id, "Welcome to Note-Valut",
                Heading("Start here"),
                Para("Use ⌘K to capture a task, event, or page. Open a note and write with the editor."),
                Check("Open Today", true),
                Check("Create a page", false))
        );

        await db.SaveChangesAsync();
    }

    private static async Task RefreshDemoCalendarAsync(NoteValutDbContext db, string userId)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var tasks = await db.Tasks.Where(t => t.UserId == userId).ToListAsync();
        foreach (var task in tasks)
        {
            task.DueDate = task.Title switch
            {
                "File receipts" => today.AddDays(-2),
                "Pack the week" => today.AddDays(-1),
                "Review week's notes" => today,
                "Review Mark's pull request" => today,
                "Reply to Anna about the kickoff" => today,
                "Draft Friday recap" => today.AddDays(2),
                _ => task.DueDate
            };

            if (task.Title is "Review Mark's pull request")
            {
                task.Status = WorkStatus.InProgress;
            }
            else if (task.Title is "Reply to Anna about the kickoff")
            {
                task.Status = WorkStatus.Todo;
            }
        }

        var events = await db.Events.Where(e => e.UserId == userId).ToListAsync();
        foreach (var item in events)
        {
            (item.Start, item.End) = item.Title switch
            {
                "Week kickoff" => Span(today.AddDays(1), 9, 30, 1),
                "Design review · Anna" => Span(today, 10, 0, 1),
                "Focus block" => Span(today, 14, 0, 2),
                "Dinner with Pete" => Span(today, 19, 0, 2),
                "Week planning" => Span(today.AddDays(3), 11, 0, 1),
                _ => (item.Start, item.End)
            };
        }

        if (events.All(e => e.Title != "Week planning"))
        {
            var (start, end) = Span(today.AddDays(3), 11, 0, 1);
            db.Events.Add(new CalendarEvent
            {
                UserId = userId,
                Title = "Week planning",
                Start = start,
                End = end,
                Description = "Set the next three days"
            });
        }

        await db.SaveChangesAsync();
        await TagDemoEventsAsync(db, userId);

        var welcome = await db.Notes.Include(n => n.Blocks).FirstOrDefaultAsync(n => n.UserId == userId && n.Title == "Welcome to Note-Valut");
        if (welcome is not null)
        {
            var stale = (welcome.Content ?? "") + string.Join(" ", welcome.Blocks.Select(b => b.Text));
            if (stale.Contains("write in blocks", StringComparison.OrdinalIgnoreCase)
                || stale.Contains("This page now saves", StringComparison.OrdinalIgnoreCase))
            {
                welcome.Content = NoteValut.Application.Common.NoteHtml.FromBlocks(
                [
                    Heading("Start here"),
                    Para("Use ⌘K to capture a task, event, or page. Open a note and write with the editor."),
                    Check("Open Today", true),
                    Check("Create a page", false)
                ]);
            }

            welcome.UpdatedAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync();
    }

    private static async Task TagDemoEventsAsync(NoteValutDbContext db, string userId)
    {
        var work = await db.Tags.FirstOrDefaultAsync(tag => tag.UserId == userId && tag.Name == "Work");
        if (work is null)
        {
            return;
        }

        var titles = new HashSet<string>(StringComparer.Ordinal)
        {
            "Design review · Anna",
            "Focus block",
            "Week kickoff",
            "Week planning"
        };
        var events = await db.Events
            .Include(item => item.EventTags)
            .Where(item => item.UserId == userId)
            .ToListAsync();

        foreach (var item in events.Where(item => titles.Contains(item.Title) && item.EventTags.Count == 0))
        {
            item.EventTags.Add(new EventTag { EventId = item.Id, TagId = work.Id });
        }
    }

    private static (DateTimeOffset Start, DateTimeOffset End) Span(DateOnly day, int hour, int minute, int hours)
    {
        var start = new DateTimeOffset(day.ToDateTime(new TimeOnly(hour, minute)), DateTimeOffset.Now.Offset);
        return (start, start.AddHours(hours));
    }

    private static Note Page(string userId, Guid? folderId, string title, params NoteBlock[] blocks)
    {
        var note = new Note { UserId = userId, FolderId = folderId, Title = title };
        var order = 0;
        foreach (var block in blocks)
        {
            block.Note = note;
            block.SortOrder = order++;
            note.Blocks.Add(block);
        }

        note.Content = NoteHtml.FromBlocks(note.Blocks);
        return note;
    }

    private static async Task BackfillSearchTextAsync(NoteValutDbContext db)
    {
        var notes = await db.Notes.Where(note => note.SearchText == "").ToListAsync();
        foreach (var note in notes)
        {
            note.SearchText = SearchIndex.ForNote(note.Title, note.Content);
        }

        var templates = await db.NoteTemplates.Where(template => template.SearchText == "").ToListAsync();
        foreach (var template in templates)
        {
            template.SearchText = SearchIndex.ForTemplate(template.Title, template.Summary, template.Content);
        }

        if (notes.Count > 0 || templates.Count > 0)
        {
            await db.SaveChangesAsync();
        }
    }

    private static NoteBlock Heading(string text) => new() { Kind = NoteBlockKind.Heading, Text = text };
    private static NoteBlock Para(string text) => new() { Kind = NoteBlockKind.Paragraph, Text = text };
    private static NoteBlock Bullet(string text) => new() { Kind = NoteBlockKind.Bullet, Text = text };
    private static NoteBlock Check(string text, bool done) => new() { Kind = NoteBlockKind.Checklist, Text = text, IsChecked = done };
}
