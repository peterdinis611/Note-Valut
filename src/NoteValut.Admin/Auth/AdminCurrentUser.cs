using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using NoteValut.Application.Abstractions;

namespace NoteValut.Admin.Auth;

public sealed class AdminCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public string UserId =>
        accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? accessor.HttpContext?.User.FindFirstValue("sub")
        ?? string.Empty;

    public bool IsAuthenticated => accessor.HttpContext?.User.Identity?.IsAuthenticated == true;
}

public sealed record AdminActor(string Id, bool Super);

public static class AdminAuthState
{
    public static async Task<string> RequireUserIdAsync(this AuthenticationStateProvider provider) =>
        (await provider.RequireActorAsync()).Id;

    public static async Task<AdminActor> RequireActorAsync(this AuthenticationStateProvider provider)
    {
        var state = await provider.GetAuthenticationStateAsync();
        var id = state.User.FindFirstValue(ClaimTypes.NameIdentifier)
                 ?? state.User.FindFirstValue("sub")
                 ?? throw new InvalidOperationException("Not signed in.");
        var super = state.User.IsInRole(AdminRoles.SuperAdmin);
        return new AdminActor(id, super);
    }
}
