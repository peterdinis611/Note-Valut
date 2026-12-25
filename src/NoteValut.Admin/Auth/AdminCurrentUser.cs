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

public static class AdminAuthState
{
    public static async Task<string> RequireUserIdAsync(this AuthenticationStateProvider provider)
    {
        var state = await provider.GetAuthenticationStateAsync();
        return state.User.FindFirstValue(ClaimTypes.NameIdentifier)
               ?? state.User.FindFirstValue("sub")
               ?? throw new InvalidOperationException("Not signed in.");
    }
}
