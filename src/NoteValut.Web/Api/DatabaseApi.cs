using Microsoft.AspNetCore.Identity;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;
using NoteValut.Infrastructure.Identity;

namespace NoteValut.Web.Api;

public static class DatabaseApi
{
    public static IEndpointRouteBuilder MapDatabaseApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/databases", async (ICurrentUser user, IDatabaseService databases) =>
            Results.Ok(await databases.ListAsync(user.UserId)));

        api.MapPost("/databases", async (ICurrentUser user, IDatabaseService databases, CreateDatabaseRequest? request) =>
            Results.Ok(await databases.CreateAsync(user.UserId, Require(request))));

        api.MapGet("/databases/schema", async (ICurrentUser user, IDatabaseService databases) =>
            Results.Ok(await databases.SchemaAsync(user.UserId)));

        api.MapPost("/databases/import-sql", async (ICurrentUser user, IDatabaseService databases, ImportSqlRequest? request) =>
            Results.Ok(await databases.ImportSqlAsync(user.UserId, Require(request).Script)));

        api.MapGet("/databases/{id:guid}", async (Guid id, ICurrentUser user, IDatabaseService databases, IContentShareService shares) =>
        {
            var access = await shares.OpenAsync(user.UserId, ContentKinds.Database, id);
            if (access is null)
            {
                return Results.NotFound(new { error = "That database is gone." });
            }

            var item = await databases.GetAsync(access.OwnerId, id, user.UserId);
            return item is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(item);
        });

        api.MapPut("/databases/{id:guid}", async (Guid id, ICurrentUser user, IDatabaseService databases, SaveDatabaseRequest? request) =>
        {
            var updated = await databases.SaveAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapDelete("/databases/{id:guid}", async (Guid id, ICurrentUser user, IDatabaseService databases) =>
            await databases.DeleteAsync(user.UserId, id) ? Results.NoContent() : Results.NotFound(new { error = "That database is gone." }));

        api.MapPost("/databases/{id:guid}/properties", async (Guid id, ICurrentUser user, IDatabaseService databases, SaveDatabasePropertyRequest? request) =>
        {
            var updated = await databases.AddPropertyAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapDelete("/databases/{id:guid}/properties/{propertyId:guid}", async (Guid id, Guid propertyId, ICurrentUser user, IDatabaseService databases) =>
        {
            var updated = await databases.RemovePropertyAsync(user.UserId, id, propertyId);
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapPost("/databases/{id:guid}/rows", async (Guid id, ICurrentUser user, IDatabaseService databases, SaveDatabaseRowRequest? request) =>
        {
            var updated = await databases.AddRowAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapPut("/databases/{id:guid}/rows/{rowId:guid}", async (Guid id, Guid rowId, ICurrentUser user, IDatabaseService databases, SaveDatabaseRowRequest? request) =>
        {
            var updated = await databases.SaveRowAsync(user.UserId, id, rowId, Require(request));
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapDelete("/databases/{id:guid}/rows/{rowId:guid}", async (Guid id, Guid rowId, ICurrentUser user, IDatabaseService databases) =>
        {
            var updated = await databases.DeleteRowAsync(user.UserId, id, rowId);
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapPut("/databases/{id:guid}/view", async (Guid id, ICurrentUser user, IDatabaseService databases, SaveDatabaseViewRequest? request) =>
        {
            var updated = await databases.SaveViewAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapGet("/databases/{id:guid}/rows/{rowId:guid}", async (Guid id, Guid rowId, ICurrentUser user, IDatabaseService databases, IContentShareService shares) =>
        {
            var access = await shares.OpenAsync(user.UserId, ContentKinds.Database, id);
            if (access is null)
            {
                return Results.NotFound(new { error = "That row is gone." });
            }

            var page = await databases.GetRowPageAsync(access.OwnerId, id, rowId);
            return page is null ? Results.NotFound(new { error = "That row is gone." }) : Results.Ok(page);
        });

        api.MapGet("/databases/{id:guid}/csv", async (Guid id, ICurrentUser user, IDatabaseService databases, IContentShareService shares) =>
        {
            var access = await shares.OpenAsync(user.UserId, ContentKinds.Database, id);
            if (access is null)
            {
                return Results.NotFound(new { error = "That database is gone." });
            }

            var csv = await databases.ExportCsvAsync(access.OwnerId, id);
            return Results.Text(csv, "text/csv");
        });

        api.MapPost("/databases/{id:guid}/csv", async (Guid id, ICurrentUser user, IDatabaseService databases, IContentShareService shares, ImportCsvRequest? request) =>
        {
            var access = await shares.OpenAsync(user.UserId, ContentKinds.Database, id);
            if (access is null || !access.CanEdit)
            {
                return Results.NotFound(new { error = "That database is gone." });
            }

            return Results.Ok(await databases.ImportCsvAsync(access.OwnerId, id, Require(request).Csv));
        });

        api.MapPost("/databases/{id:guid}/views", async (Guid id, ICurrentUser user, IDatabaseService databases, IContentShareService shares, SaveDatabaseSavedViewRequest? request) =>
        {
            var access = await shares.OpenAsync(user.UserId, ContentKinds.Database, id);
            if (access is null)
            {
                return Results.NotFound(new { error = "That database is gone." });
            }

            var updated = await databases.SaveSavedViewAsync(access.OwnerId, id, user.UserId, Require(request));
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapDelete("/databases/{id:guid}/views/{viewId:guid}", async (Guid id, Guid viewId, ICurrentUser user, IDatabaseService databases, IContentShareService shares) =>
        {
            var access = await shares.OpenAsync(user.UserId, ContentKinds.Database, id);
            if (access is null)
            {
                return Results.NotFound(new { error = "That database is gone." });
            }

            var updated = await databases.DeleteSavedViewAsync(access.OwnerId, id, user.UserId, viewId);
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapPost("/databases/{id:guid}/templates", async (Guid id, ICurrentUser user, IDatabaseService databases, SaveDatabaseRowTemplateRequest? request) =>
        {
            var updated = await databases.SaveTemplateAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapDelete("/databases/{id:guid}/templates/{templateId:guid}", async (Guid id, Guid templateId, ICurrentUser user, IDatabaseService databases) =>
        {
            var updated = await databases.DeleteTemplateAsync(user.UserId, id, templateId);
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapPost("/databases/{id:guid}/actions", async (Guid id, ICurrentUser user, IDatabaseService databases, SaveDatabaseActionRequest? request) =>
        {
            var updated = await databases.SaveActionAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapDelete("/databases/{id:guid}/actions/{actionId:guid}", async (Guid id, Guid actionId, ICurrentUser user, IDatabaseService databases) =>
        {
            var updated = await databases.DeleteActionAsync(user.UserId, id, actionId);
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapPost("/databases/{id:guid}/rows/{rowId:guid}/actions/{actionId:guid}", async (Guid id, Guid rowId, Guid actionId, ICurrentUser user, IDatabaseService databases, IContentShareService shares) =>
        {
            var access = await shares.OpenAsync(user.UserId, ContentKinds.Database, id);
            if (access is null || !access.CanEdit)
            {
                return Results.NotFound(new { error = "That database is gone." });
            }

            var updated = await databases.RunActionAsync(access.OwnerId, id, rowId, actionId);
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapGet("/databases/{id:guid}/rows/{rowId:guid}/comments", async (Guid id, Guid rowId, ICurrentUser user, IDatabaseService databases, IContentShareService shares) =>
        {
            var access = await shares.OpenAsync(user.UserId, ContentKinds.Database, id);
            return access is null
                ? Results.NotFound(new { error = "That row is gone." })
                : Results.Ok(await databases.ListRowCommentsAsync(access.OwnerId, id, rowId));
        });

        api.MapPut("/databases/{id:guid}/rows/{rowId:guid}/comments", async (Guid id, Guid rowId, ICurrentUser user, IDatabaseService databases, IContentShareService shares, SaveDatabaseRowCommentRequest? request) =>
        {
            var access = await shares.OpenAsync(user.UserId, ContentKinds.Database, id);
            if (access is null)
            {
                return Results.NotFound(new { error = "That row is gone." });
            }

            return Results.Ok(await databases.SaveRowCommentAsync(access.OwnerId, id, rowId, user.UserId, Require(request)));
        });

        api.MapDelete("/databases/{id:guid}/rows/{rowId:guid}/comments/{commentId:guid}", async (Guid id, Guid rowId, Guid commentId, ICurrentUser user, IDatabaseService databases, IContentShareService shares) =>
            await OpenDatabase(user, shares, id) is { } owner
                && await databases.DeleteRowCommentAsync(owner, id, rowId, commentId, user.UserId)
                ? Results.NoContent()
                : Results.NotFound(new { error = "That comment is gone." }));

        api.MapPost("/databases/{id:guid}/automations", async (Guid id, ICurrentUser user, IDatabaseService databases, SaveDatabaseAutomationRequest? request) =>
        {
            var updated = await databases.SaveAutomationAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapDelete("/databases/{id:guid}/automations/{automationId:guid}", async (Guid id, Guid automationId, ICurrentUser user, IDatabaseService databases) =>
        {
            var updated = await databases.DeleteAutomationAsync(user.UserId, id, automationId);
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapPut("/databases/{id:guid}/form", async (Guid id, ICurrentUser user, IDatabaseService databases, SaveDatabaseFormRequest? request) =>
        {
            var updated = await databases.SaveFormAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        api.MapPut("/databases/{id:guid}/chart", async (Guid id, ICurrentUser user, IDatabaseService databases, SaveDatabaseChartRequest? request) =>
        {
            var updated = await databases.SaveChartAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That database is gone." }) : Results.Ok(updated);
        });

        app.MapGet("/api/public/forms/{token}", async (string token, IDatabaseService databases) =>
        {
            var form = await databases.ReadFormAsync(token);
            return form is null ? Results.NotFound(new { error = "That form is closed." }) : Results.Ok(form);
        }).AllowAnonymous().RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Share);

        app.MapPost("/api/public/forms/{token}", async (string token, IDatabaseService databases, PublicFormSubmitRequest? request) =>
        {
            await databases.SubmitFormAsync(token, Require(request));
            return Results.NoContent();
        }).AllowAnonymous().DisableAntiforgery().RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Share);

        api.MapGet("/people", async (ICurrentUser user, IDatabaseService databases) =>
            Results.Ok(await databases.PeopleAsync(user.UserId)));

        api.MapGet("/inbox", async (ICurrentUser user, IInboxService inbox) =>
            Results.Ok(await inbox.ListAsync(user.UserId)));

        api.MapPost("/inbox/{id:guid}/read", async (Guid id, ICurrentUser user, IInboxService inbox) =>
        {
            await inbox.MarkReadAsync(user.UserId, id);
            return Results.NoContent();
        });

        api.MapPost("/inbox/read", async (ICurrentUser user, IInboxService inbox) =>
        {
            await inbox.MarkAllReadAsync(user.UserId);
            return Results.NoContent();
        });

        api.MapPost("/presence", async (ICurrentUser user, IContentShareService shares, IPresenceService presence, UserManager<ApplicationUser> accounts, PresenceBeatRequest? request) =>
        {
            var beat = Require(request);
            var kind = beat.Kind is ContentKinds.Database ? ContentKinds.Database : ContentKinds.Note;
            var access = await shares.OpenAsync(user.UserId, kind, beat.Id);
            if (access is null)
            {
                return Results.NotFound(new { error = "That page is gone." });
            }

            var account = await accounts.FindByIdAsync(user.UserId);
            var name = string.IsNullOrWhiteSpace(account?.DisplayName) ? account?.Email ?? "" : account.DisplayName;
            presence.Beat(kind, beat.Id, user.UserId, name, beat.Editing);
            return Results.Ok(presence.List(kind, beat.Id));
        });

        api.MapGet("/presence", async (string kind, Guid id, ICurrentUser user, IContentShareService shares, IPresenceService presence) =>
        {
            var pageKind = kind is ContentKinds.Database ? ContentKinds.Database : ContentKinds.Note;
            var access = await shares.OpenAsync(user.UserId, pageKind, id);
            return access is null
                ? Results.NotFound(new { error = "That page is gone." })
                : Results.Ok(presence.List(pageKind, id));
        });

        api.MapGet("/notes", async (ICurrentUser user, INoteService notes) =>
            Results.Ok(await notes.ListAsync(user.UserId, new NoteQuery { Limit = 40 })));

        api.MapGet("/notes/lookup", async (ICurrentUser user, INoteService notes, string? q = null) =>
            Results.Ok(await notes.LookupAsync(user.UserId, q)));

        api.MapGet("/graph", async (ICurrentUser user, INoteService notes, Guid? around = null, int depth = 2) =>
            Results.Ok(await notes.GraphAsync(user.UserId, around, depth)));

        api.MapPost("/graph/links", async (ICurrentUser user, INoteService notes, GraphLinkRequest? request, Guid? around = null, int depth = 2) =>
        {
            var body = Require(request);
            var graph = await notes.AddGraphLinkAsync(user.UserId, body.SourceId, body.TargetId, around, depth);
            return graph is null ? Results.NotFound(new { error = "That page is gone." }) : Results.Ok(graph);
        });

        api.MapDelete("/graph/links", async (ICurrentUser user, INoteService notes, Guid sourceId, Guid targetId, Guid? around = null, int depth = 2) =>
        {
            var graph = await notes.RemoveGraphLinkAsync(user.UserId, sourceId, targetId, around, depth);
            return graph is null ? Results.NotFound(new { error = "That page is gone." }) : Results.Ok(graph);
        });

        api.MapGet("/notes/{id:guid}/outgoing", async (Guid id, ICurrentUser user, INoteService notes) =>
            Results.Ok(await notes.OutgoingAsync(user.UserId, id)));

        api.MapGet("/notes/{id:guid}/unlinked", async (Guid id, ICurrentUser user, INoteService notes) =>
            Results.Ok(await notes.UnlinkedMentionsAsync(user.UserId, id)));

        api.MapGet("/notes/{id:guid}/preview", async (Guid id, ICurrentUser user, INoteService notes) =>
        {
            var preview = await notes.PreviewAsync(user.UserId, id);
            return preview is null ? Results.NotFound(new { error = "That page is gone." }) : Results.Ok(preview);
        });

        api.MapPost("/notes/daily", async (ICurrentUser user, INoteService notes, DailyNoteRequest? request) =>
            Results.Ok(await notes.OpenDailyAsync(user.UserId, request?.Date ?? DateOnly.FromDateTime(DateTime.Today), request?.Language)));

        api.MapGet("/notes/markdown", async (ICurrentUser user, INoteService notes, Guid? id = null) =>
            Results.Ok(await notes.ExportMarkdownAsync(user.UserId, id)));

        api.MapGet("/notes/markdown.zip", async (ICurrentUser user, INoteService notes) =>
        {
            var files = await notes.ExportMarkdownAsync(user.UserId);
            var stream = new MemoryStream();
            using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var file in files)
                {
                    var entry = zip.CreateEntry(file.FileName);
                    await using var writer = new StreamWriter(entry.Open());
                    await writer.WriteAsync(file.Markdown);
                }
            }

            stream.Position = 0;
            return Results.File(stream, "application/zip", "note-valut-markdown.zip");
        });

        api.MapPost("/notes/markdown", async (HttpRequest request, ICurrentUser user, INoteService notes) =>
        {
            if (!request.HasFormContentType)
            {
                return Results.BadRequest(new { error = "Send Markdown files as a form upload." });
            }

            var form = await request.ReadFormAsync();
            var files = new List<(string FileName, string Markdown)>();
            foreach (var upload in form.Files)
            {
                await ReadMarkdownUploadAsync(upload, files);
            }

            return Results.Ok(await notes.ImportMarkdownAsync(user.UserId, files));
        }).DisableAntiforgery();

        api.MapGet("/notes/{id:guid}/backlinks", async (Guid id, ICurrentUser user, INoteService notes) =>
            Results.Ok(await notes.BacklinksAsync(user.UserId, id)));

        api.MapGet("/notes/{id:guid}/revisions", async (Guid id, ICurrentUser user, INoteService notes) =>
            Results.Ok(await notes.ListRevisionsAsync(user.UserId, id)));

        api.MapGet("/notes/{id:guid}/revisions/{revisionId:guid}", async (Guid id, Guid revisionId, ICurrentUser user, INoteService notes) =>
        {
            var revision = await notes.GetRevisionAsync(user.UserId, id, revisionId);
            return revision is null ? Results.NotFound(new { error = "That version is gone." }) : Results.Ok(revision);
        });

        api.MapPost("/notes/{id:guid}/revisions/{revisionId:guid}/restore", async (Guid id, Guid revisionId, ICurrentUser user, INoteService notes) =>
        {
            var restored = await notes.RestoreRevisionAsync(user.UserId, id, revisionId);
            return restored is null ? Results.NotFound(new { error = "That version is gone." }) : Results.Ok(restored);
        });

        api.MapPut("/notes/{id:guid}/appearance", async (Guid id, ICurrentUser user, INoteService notes, SaveNoteAppearanceRequest? request) =>
        {
            var updated = await notes.SetAppearanceAsync(user.UserId, id, Require(request));
            return updated is null ? Results.NotFound(new { error = "That page is gone." }) : Results.Ok(updated);
        });

        api.MapPost("/notes/{id:guid}/lock", async (Guid id, ICurrentUser user, INoteService notes, bool locked = true) =>
        {
            var updated = await notes.SetLockedAsync(user.UserId, id, locked);
            return updated is null ? Results.NotFound(new { error = "That page is gone." }) : Results.Ok(updated);
        });

        api.MapGet("/notes/{id:guid}/comments", async (Guid id, ICurrentUser user, INoteService notes, IContentShareService shares) =>
        {
            var access = await shares.OpenAsync(user.UserId, ContentKinds.Note, id);
            return access is null ? Results.NotFound(new { error = "That page is gone." }) : Results.Ok(await notes.ListCommentsAsync(access.OwnerId, id));
        });

        api.MapPut("/notes/{id:guid}/comments", async (Guid id, ICurrentUser user, INoteService notes, IContentShareService shares, SaveNoteCommentRequest? request) =>
        {
            var access = await shares.OpenAsync(user.UserId, ContentKinds.Note, id);
            if (access is null)
            {
                return Results.NotFound(new { error = "That page is gone." });
            }

            return Results.Ok(await notes.SaveCommentAsync(access.OwnerId, id, Require(request), user.UserId));
        });

        api.MapDelete("/notes/{id:guid}/comments/{commentId:guid}", async (Guid id, Guid commentId, ICurrentUser user, INoteService notes, IContentShareService shares) =>
        {
            var access = await shares.OpenAsync(user.UserId, ContentKinds.Note, id);
            return access is not null && await notes.DeleteCommentAsync(access.OwnerId, id, commentId, user.UserId)
                ? Results.NoContent()
                : Results.NotFound(new { error = "That comment is gone." });
        });

        api.MapPost("/sync-blocks", async (ICurrentUser user, INoteService notes, SyncBlockRequest? request) =>
            Results.Ok(await notes.CreateSyncedBlockAsync(user.UserId, request?.Content)));

        api.MapGet("/sync-blocks/{id:guid}", async (Guid id, ICurrentUser user, INoteService notes) =>
        {
            var block = await notes.GetSyncedBlockAsync(user.UserId, id);
            return block is null ? Results.NotFound(new { error = "That synced block is gone." }) : Results.Ok(block);
        });

        api.MapGet("/link-preview", async (string? url, ILinkPreviewService preview) =>
            Results.Ok(await preview.ReadAsync(url ?? "")));

        api.MapPost("/vault-files", async (HttpRequest request, ICurrentUser user, IVaultFileService files) =>
        {
            if (!request.HasFormContentType)
            {
                return Results.BadRequest(new { error = "Send the file as a form upload." });
            }

            var form = await request.ReadFormAsync();
            var upload = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
            if (upload is null)
            {
                return Results.BadRequest(new { error = "Choose a file to attach." });
            }

            await using var stream = upload.OpenReadStream();
            return Results.Ok(await files.AddAsync(user.UserId, upload.FileName, upload.ContentType, stream, upload.Length));
        }).DisableAntiforgery().RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Upload);

        api.MapGet("/vault-files/{id:guid}", async (Guid id, ICurrentUser user, IVaultFileService files) =>
        {
            var open = await files.OpenAsync(user.UserId, id);
            return open is null
                ? Results.NotFound(new { error = "That file is gone." })
                : Results.File(open.Content, "application/octet-stream", open.File.FileName);
        });

        return app;
    }

    private static T Require<T>(T? request) where T : class =>
        request ?? throw new ValidationException("The request is not valid.");

    private static async Task<string?> OpenDatabase(ICurrentUser user, IContentShareService shares, Guid id)
    {
        var access = await shares.OpenAsync(user.UserId, ContentKinds.Database, id);
        return access?.OwnerId;
    }

    private static async Task ReadMarkdownUploadAsync(IFormFile upload, List<(string FileName, string Markdown)> files)
    {
        var name = Path.GetFileName(upload.FileName);
        if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            await using var stream = upload.OpenReadStream();
            using var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Read);
            foreach (var entry in zip.Entries)
            {
                if (!entry.FullName.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || entry.FullName.Contains("__MACOSX", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                using var reader = new StreamReader(entry.Open());
                files.Add((Path.GetFileName(entry.FullName), await reader.ReadToEndAsync()));
            }

            return;
        }

        if (!name.EndsWith(".md", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
        {
            throw new ValidationException("Choose a Markdown file.");
        }

        using var text = new StreamReader(upload.OpenReadStream());
        files.Add((name, await text.ReadToEndAsync()));
    }
}

public sealed record SyncBlockRequest(string? Content);

public sealed record DailyNoteRequest(DateOnly? Date, string? Language);
