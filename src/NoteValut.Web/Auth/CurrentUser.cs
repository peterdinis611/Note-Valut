using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using NoteValut.Application.Abstractions;

namespace NoteValut.Web.Auth;

public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public string UserId =>
        accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? accessor.HttpContext?.User.FindFirstValue("sub")
        ?? string.Empty;
    public bool IsAuthenticated => accessor.HttpContext?.User.Identity?.IsAuthenticated == true;
}

public static class AuthStateExtensions
{
    public static async Task<string> RequireUserIdAsync(this AuthenticationStateProvider provider)
    {
        var state = await provider.GetAuthenticationStateAsync();
        return state.User.FindFirstValue(ClaimTypes.NameIdentifier)
               ?? state.User.FindFirstValue("sub")
               ?? throw new InvalidOperationException("Not signed in.");
    }
}
