using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;

namespace NoteValut.Web.Api;

public static class FileApi
{
    public static IEndpointRouteBuilder MapFileApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/notes/{noteId:guid}/files", async (Guid noteId, ICurrentUser user, INoteFileService files) =>
        {
            try
            {
                return Results.Ok(await files.ListAsync(user.UserId, noteId));
            }
            catch (ValidationException ex)
            {
                return Results.BadRequest(new { error = ex.Message, errors = ex.Errors });
            }
        });

        api.MapPost("/notes/{noteId:guid}/files", async (Guid noteId, HttpRequest request, ICurrentUser user, INoteFileService files) =>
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
            var saved = await files.AddAsync(user.UserId, noteId, upload.FileName, upload.ContentType, stream, upload.Length);
            return Results.Ok(saved);
        }).DisableAntiforgery().RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Upload);

        api.MapGet("/files/{id:guid}", (Guid id, ICurrentUser user, INoteFileService files, HttpContext http, bool download = false) =>
            ServeAsync(id, user, files, http, download));

        api.MapGet("/files/{id:guid}/download", (Guid id, ICurrentUser user, INoteFileService files, HttpContext http) =>
            ServeAsync(id, user, files, http, true));

        api.MapDelete("/files/{id:guid}", async (Guid id, ICurrentUser user, INoteFileService files) =>
            await files.DeleteAsync(user.UserId, id) ? Results.NoContent() : Results.NotFound(new { error = "That file is gone." }));

        return app;
    }

    private static async Task<IResult> ServeAsync(Guid id, ICurrentUser user, INoteFileService files, HttpContext http, bool download)
    {
        var open = await files.OpenAsync(user.UserId, id);
        if (open is null)
        {
            return Results.NotFound(new { error = "That file is gone." });
        }

        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
        http.Response.Headers["X-Download-Options"] = "noopen";
        var inline = !download && open.File.Kind is "image" or "video" or "audio" or "pdf" or "text" or "csv";
        var safeName = SafeDownloadName(open.File.FileName);
        if (inline)
        {
            http.Response.Headers.ContentDisposition = $"inline; filename=\"{safeName}\"; filename*=UTF-8''{Uri.EscapeDataString(open.File.FileName)}";
            return Results.Stream(open.Content, open.File.ContentType, enableRangeProcessing: true);
        }

        return Results.File(open.Content, "application/octet-stream", open.File.FileName, enableRangeProcessing: true);
    }

    private static string SafeDownloadName(string fileName)
    {
        var cleaned = string.Concat((fileName ?? "file").Where(ch => ch is not '"' and not '\\' && !char.IsControl(ch)));
        return string.IsNullOrWhiteSpace(cleaned) ? "file" : cleaned;
    }
}
