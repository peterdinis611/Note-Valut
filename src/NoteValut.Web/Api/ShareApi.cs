using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;

namespace NoteValut.Web.Api;

public static class ShareApi
{
    public static IEndpointRouteBuilder MapShareApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/notes/{id:guid}/share", async (Guid id, ICurrentUser user, INoteShareService shares) =>
        {
            var share = await shares.GetAsync(user.UserId, id);
            return share is null ? Results.NoContent() : Results.Ok(share);
        });

        api.MapPost("/notes/{id:guid}/share", async (Guid id, ICurrentUser user, INoteShareService shares, bool rotate = false) =>
        {
            var share = await shares.PublishAsync(user.UserId, id, rotate);
            return share is null ? Results.NotFound(new { error = "This page is gone." }) : Results.Ok(share);
        }).RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Share);

        api.MapDelete("/notes/{id:guid}/share", async (Guid id, ICurrentUser user, INoteShareService shares) =>
            await shares.RevokeAsync(user.UserId, id) ? Results.NoContent() : Results.NotFound(new { error = "This page is gone." }));

        api.MapPost("/notes/{id:guid}/pdf", async (Guid id, HttpRequest request, ICurrentUser user, INoteShareService shares) =>
        {
            if (!request.HasFormContentType)
            {
                return Results.BadRequest(new { error = "Send the PDF as a form upload." });
            }

            var form = await request.ReadFormAsync();
            var email = form["email"].ToString();
            var sender = form["sender"].ToString();
            var language = form["language"].ToString();
            var upload = form.Files.GetFile("pdf") ?? form.Files.FirstOrDefault();
            if (upload is null)
            {
                return Results.BadRequest(new { error = "The PDF could not be sent." });
            }

            await using var stream = upload.OpenReadStream();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            try
            {
                await shares.SendPdfAsync(user.UserId, id, email, sender, language, buffer.ToArray());
                return Results.NoContent();
            }
            catch (ValidationException ex)
            {
                return Results.BadRequest(new { error = ex.Message, errors = ex.Errors });
            }
        }).DisableAntiforgery().RequireRateLimiting(NoteValut.Web.Security.RateLimiting.Share);

        app.MapGet("/read/{token}/files/{id:guid}", async (string token, Guid id, INoteFileService files, HttpContext http, bool download = false) =>
        {
            var open = await files.OpenSharedAsync(token, id);
            if (open is null)
            {
                return Results.NotFound();
            }

            http.Response.Headers["X-Content-Type-Options"] = "nosniff";
            http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            http.Response.Headers["Cache-Control"] = "private, no-store";
            var inline = !download && open.File.Kind is "image" or "video" or "pdf" or "text" or "csv";
            if (inline)
            {
                var safeName = string.Concat(open.File.FileName.Where(ch => ch is not '"' and not '\\' && !char.IsControl(ch)));
                http.Response.Headers.ContentDisposition = $"inline; filename=\"{(string.IsNullOrWhiteSpace(safeName) ? "file" : safeName)}\"";
                return Results.Stream(open.Content, open.File.ContentType, enableRangeProcessing: true);
            }

            return Results.File(open.Content, "application/octet-stream", open.File.FileName, enableRangeProcessing: true);
        }).AllowAnonymous();

        return app;
    }
}
