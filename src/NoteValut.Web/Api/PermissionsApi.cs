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
