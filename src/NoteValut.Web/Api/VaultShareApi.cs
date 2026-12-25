using NoteValut.Application.Abstractions;
using NoteValut.Application.Dtos;

namespace NoteValut.Web.Api;

public static class VaultShareApi
{
    public static IEndpointRouteBuilder MapVaultShareApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/shares/{kind}/{id:guid}", async (string kind, Guid id, ICurrentUser user, IContentShareService shares) =>
        {
            var access = await shares.OpenAsync(user.UserId, kind, id);
            if (access is null || access.OwnerId != user.UserId)
            {
                return Results.NotFound(new { error = "This page is gone." });
            }

            return Results.Ok(await shares.ListGrantsAsync(user.UserId, kind, id));
        });

        api.MapPut("/shares/{kind}/{id:guid}", async (string kind, Guid id, ICurrentUser user, IContentShareService shares, SetContentShareRequest? request) =>
        {
            if (request is null || string.IsNullOrWhiteSpace(request.Role))
            {
                return Results.BadRequest(new { error = "That page or role is not valid." });
            }

            await shares.SetGrantAsync(user.UserId, kind, id, request.Role, request.CanEdit, request.Assigned);
            return Results.NoContent();
        });

        api.MapGet("/shares/incoming/{kind}", async (string kind, ICurrentUser user, IContentShareService shares) =>
            Results.Ok(await shares.ListIncomingAsync(user.UserId, kind)));

        api.MapGet("/vault/backup.zip", async (ICurrentUser user, IVaultBackupService backup) =>
        {
            var bytes = await backup.ExportAsync(user.UserId);
            return Results.File(bytes, "application/zip", "note-valut-backup.zip");
        });

        api.MapPost("/vault/backup", async (HttpRequest request, ICurrentUser user, IVaultBackupService backup) =>
        {
            if (!request.HasFormContentType)
            {
                return Results.BadRequest(new { error = "Send the backup as a form upload." });
            }

            var form = await request.ReadFormAsync();
            var upload = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
            if (upload is null || upload.Length <= 0)
            {
                return Results.BadRequest(new { error = "Choose a vault backup to restore." });
            }

            if (upload.Length > 80 * 1024 * 1024)
            {
                return Results.BadRequest(new { error = "A backup can be at most 80 MB." });
            }

            await using var stream = upload.OpenReadStream();
            await backup.RestoreAsync(user.UserId, stream);
            return Results.NoContent();
        }).DisableAntiforgery();

        return app;
    }
}
