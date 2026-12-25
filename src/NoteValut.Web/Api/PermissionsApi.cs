using NoteValut.Application.Abstractions;
using NoteValut.Application.Dtos;

namespace NoteValut.Web.Api;

public static class PermissionsApi
{
    public static IEndpointRouteBuilder MapPermissionsApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/permissions").RequireAuthorization();

        api.MapGet("/", async (ICurrentUser user, IPageAccessService access, string? q = null) =>
        {
            if (!user.IsAuthenticated || string.IsNullOrWhiteSpace(user.UserId))
            {
                return Results.Unauthorized();
            }

            if (!await access.CanManageAccessAsync(user.UserId))
            {
                return Results.Json(new { error = "Only an admin can change access." }, statusCode: StatusCodes.Status403Forbidden);
            }

            return Results.Ok(await access.GetBoardAsync(user.UserId, q));
        });

        api.MapPut("/accounts/{id}/roles", async (string id, ICurrentUser user, IPageAccessService access, SetAccountRoleRequest? request) =>
        {
            if (!user.IsAuthenticated || string.IsNullOrWhiteSpace(user.UserId))
            {
                return Results.Unauthorized();
            }

            if (request is null || string.IsNullOrWhiteSpace(request.Role))
            {
                return Results.BadRequest(new { error = "That role cannot be changed here." });
            }

            await access.SetAccountRoleAsync(user.UserId, id, request.Role, request.Assigned);
            return Results.NoContent();
        });

        api.MapPost("/roles", async (ICurrentUser user, IPageAccessService access, CreateCustomRoleRequest? request) =>
        {
            if (!user.IsAuthenticated || string.IsNullOrWhiteSpace(user.UserId))
            {
                return Results.Unauthorized();
            }

            if (request is null || string.IsNullOrWhiteSpace(request.Name))
            {
                return Results.BadRequest(new { error = "Use a short permission name with letters or numbers." });
            }

            var name = await access.CreateCustomRoleAsync(user.UserId, request.Name);
            return Results.Ok(new { name });
        });

        api.MapPut("/roles/{name}", async (string name, ICurrentUser user, IPageAccessService access, RenameCustomRoleRequest? request) =>
        {
            if (!user.IsAuthenticated || string.IsNullOrWhiteSpace(user.UserId))
            {
                return Results.Unauthorized();
            }

            if (request is null || string.IsNullOrWhiteSpace(request.Name))
            {
                return Results.BadRequest(new { error = "Use a short permission name with letters or numbers." });
            }

            var renamed = await access.RenameCustomRoleAsync(user.UserId, Uri.UnescapeDataString(name), request.Name);
            return Results.Ok(new { name = renamed });
        });

        api.MapGet("/invites", async (ICurrentUser user, IAccountInviteService invites) =>
        {
            if (!user.IsAuthenticated || string.IsNullOrWhiteSpace(user.UserId))
            {
                return Results.Unauthorized();
            }

            return Results.Ok(await invites.ListAsync(user.UserId));
        });

        api.MapPost("/invites", async (HttpContext http, ICurrentUser user, IAccountInviteService invites, InviteAccountRequest? request) =>
        {
            if (!user.IsAuthenticated || string.IsNullOrWhiteSpace(user.UserId))
            {
                return Results.Unauthorized();
            }

            if (request is null)
            {
                return Results.BadRequest(new { error = "Enter a valid email." });
            }

            var created = await invites.CreateAsync(user.UserId, request.Email, request.Role, $"{http.Request.Scheme}://{http.Request.Host}", "en");
            return Results.Ok(created);
        });

        api.MapDelete("/invites/{id:guid}", async (Guid id, ICurrentUser user, IAccountInviteService invites) =>
        {
            if (!user.IsAuthenticated || string.IsNullOrWhiteSpace(user.UserId))
            {
                return Results.Unauthorized();
            }

            await invites.RevokeAsync(user.UserId, id);
            return Results.NoContent();
        });

        api.MapDelete("/roles/{name}", async (string name, ICurrentUser user, IPageAccessService access) =>
        {
            if (!user.IsAuthenticated || string.IsNullOrWhiteSpace(user.UserId))
            {
                return Results.Unauthorized();
            }

            await access.DeleteCustomRoleAsync(user.UserId, Uri.UnescapeDataString(name));
            return Results.NoContent();
        });

        api.MapPut("/pages", async (ICurrentUser user, IPageAccessService access, SetPageGrantRequest? request) =>
        {
            if (!user.IsAuthenticated || string.IsNullOrWhiteSpace(user.UserId))
            {
                return Results.Unauthorized();
            }

            if (request is null)
            {
                return Results.BadRequest(new { error = "That page or role is not valid." });
            }

            await access.SetPageGrantAsync(user.UserId, request.PageId, request.Role, request.Allowed);
            return Results.NoContent();
        });

        return app;
    }
}
