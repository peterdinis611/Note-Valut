using NoteValut.Application.Common;

namespace NoteValut.Infrastructure.Services;

internal static class RemoteSite
{
    public static Uri Require(string raw, string invalidMessage, bool allowLocalHttp)
    {
        var value = (raw ?? string.Empty).Trim().TrimEnd('/');
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || string.IsNullOrWhiteSpace(uri.Host)
            || uri.Host.Contains(' ', StringComparison.Ordinal))
        {
            throw new ValidationException(invalidMessage);
        }

        var local = uri.IsLoopback || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase);
        if (uri.Scheme == Uri.UriSchemeHttps || (allowLocalHttp && local && uri.Scheme == Uri.UriSchemeHttp))
        {
            return uri;
        }

        throw new ValidationException(invalidMessage);
    }

    public static string Combine(Uri site, string path) =>
        site.GetLeftPart(UriPartial.Authority).TrimEnd('/') + (path.StartsWith('/') ? path : "/" + path);
}
