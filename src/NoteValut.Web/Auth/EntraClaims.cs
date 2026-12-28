using System.Security.Claims;
using NoteValut.Application.Validation;

namespace NoteValut.Web.Auth;

public static class EntraClaims
{
    public const string Provider = "Entra";

    public static string? ProviderKey(ClaimsPrincipal user) =>
        First(user, "oid", "http://schemas.microsoft.com/identity/claims/objectidentifier", ClaimTypes.NameIdentifier, "sub");

    public static string? Email(ClaimsPrincipal user)
    {
        foreach (var type in new[] { "email", ClaimTypes.Email, "preferred_username", "upn", ClaimTypes.Upn })
        {
            var email = NormalizeEmail(First(user, type));
            if (email is not null)
            {
                return email;
            }
        }

        return null;
    }

    public static string? DisplayName(ClaimsPrincipal user) =>
        First(user, "name", ClaimTypes.Name, "given_name");

    public static string? NormalizeEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        var marker = text.IndexOf("#EXT#", StringComparison.OrdinalIgnoreCase);
        if (marker > 0)
        {
            var local = text[..marker];
            var split = local.LastIndexOf('_');
            if (split <= 0 || split == local.Length - 1)
            {
                return null;
            }

            text = local[..split] + "@" + local[(split + 1)..];
        }

        var at = text.IndexOf('@');
        if (at <= 0 || at != text.LastIndexOf('@') || at == text.Length - 1 || !text[(at + 1)..].Contains('.'))
        {
            return null;
        }

        var normalized = AuthRules.NormalizeEmail(text);
        return AuthRules.IsEmail(normalized) ? normalized : null;
    }

    private static string? First(ClaimsPrincipal user, params string[] types)
    {
        foreach (var type in types)
        {
            var value = user.FindFirst(type)?.Value;
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return null;
    }
}
