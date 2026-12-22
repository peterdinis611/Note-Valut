using NoteValut.Application.Abstractions;
using NoteValut.Application.Common;
using NoteValut.Application.Dtos;

namespace NoteValut.Web.Api;

public static class TemplateApi
{
    public static IEndpointRouteBuilder MapTemplateApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/templates", async (ICurrentUser user, INoteTemplateService templates, string? search = null, string? lang = null, int limit = 80) =>
            Results.Ok(await templates.ListAsync(user.UserId, new TemplateQuery { Search = search, Language = lang, Limit = limit })));

        api.MapPost("/templates", async (ICurrentUser user, INoteTemplateService templates, CreateTemplateRequest request) =>
            Results.Ok(await templates.CreateAsync(user.UserId, request)));

        api.MapGet("/templates/{id:guid}", async (Guid id, ICurrentUser user, INoteTemplateService templates, string? lang = null) =>
        {
            var template = await templates.GetAsync(user.UserId, id, lang);
            return template is null ? Results.NotFound(new { error = "That template is gone." }) : Results.Ok(template);
        });

        api.MapPut("/templates/{id:guid}", async (Guid id, ICurrentUser user, INoteTemplateService templates, SaveTemplateRequest request) =>
        {
            var saved = await templates.SaveAsync(user.UserId, id, request);
            return saved is null ? Results.NotFound(new { error = "That template is gone." }) : Results.Ok(saved);
        });

        api.MapDelete("/templates/{id:guid}", async (Guid id, ICurrentUser user, INoteTemplateService templates) =>
            await templates.DeleteAsync(user.UserId, id) ? Results.NoContent() : Results.NotFound(new { error = "That template is gone." }));

        api.MapPost("/templates/{id:guid}/apply", async (Guid id, ICurrentUser user, INoteTemplateService templates, string? lang = null) =>
            Results.Ok(await templates.ApplyAsync(user.UserId, id, lang)));

        return app;
    }
}
