using System.Net;
using System.Net.Sockets;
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
            || uri.Host.Contains(' ', StringComparison.Ordinal)
            || uri.Host.Contains('\\', StringComparison.Ordinal)
            || uri.IsUnc)
        {
            throw new ValidationException(invalidMessage);
        }

        if (IsBlockedHost(uri.Host))
        {
            throw new ValidationException(invalidMessage);
        }

        var local = IsLoopbackHost(uri);
        if (uri.Scheme == Uri.UriSchemeHttps || (allowLocalHttp && local && uri.Scheme == Uri.UriSchemeHttp))
        {
            EnsureResolvedSafe(uri, allowLocalHttp, invalidMessage);
            return uri;
        }

        throw new ValidationException(invalidMessage);
    }

    public static Uri Recheck(string raw, string invalidMessage, bool allowLocalHttp) =>
        Require(raw, invalidMessage, allowLocalHttp);

    public static string Combine(Uri site, string path) =>
        site.GetLeftPart(UriPartial.Authority).TrimEnd('/') + (path.StartsWith('/') ? path : "/" + path);

    private static bool IsLoopbackHost(Uri uri) =>
        uri.IsLoopback || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase);

    private static bool IsBlockedHost(string host)
    {
        var value = host.Trim().TrimEnd('.').ToLowerInvariant();
        return value is "metadata.google.internal" or "metadata" or "instance-data"
            || value.EndsWith(".internal", StringComparison.Ordinal)
            || value.EndsWith(".localhost", StringComparison.Ordinal);
    }

    private static void EnsureResolvedSafe(Uri uri, bool allowLocalHttp, string invalidMessage)
    {
        IPAddress[] addresses;
        try
        {
            addresses = Dns.GetHostAddresses(uri.IdnHost);
        }
        catch (SocketException)
        {
            throw new ValidationException(invalidMessage);
        }

        if (addresses.Length == 0)
        {
            throw new ValidationException(invalidMessage);
        }

        var hostIsLoopback = IsLoopbackHost(uri);
        foreach (var address in addresses)
        {
            var ip = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
            if (IsMetadata(ip) || IsLinkLocal(ip) || IsPrivate(ip))
            {
                throw new ValidationException(invalidMessage);
            }

            if (IPAddress.IsLoopback(ip))
            {
                if (!hostIsLoopback || !allowLocalHttp)
                {
                    throw new ValidationException(invalidMessage);
                }

                continue;
            }

            if (ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.IsIPv6Multicast || IsMulticastV4(ip))
            {
                throw new ValidationException(invalidMessage);
            }
        }
    }

    private static bool IsMetadata(IPAddress address) =>
        address.Equals(IPAddress.Parse("169.254.169.254"))
        || address.Equals(IPAddress.Parse("fd00:ec2::254"));

    private static bool IsLinkLocal(IPAddress address)
    {
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            return bytes[0] == 169 && bytes[1] == 254;
        }

        return address.IsIPv6LinkLocal;
    }

    private static bool IsPrivate(IPAddress address)
    {
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            return bytes[0] == 10
                || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                || (bytes[0] == 192 && bytes[1] == 168)
                || (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127)
                || bytes[0] == 0;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var bytes = address.GetAddressBytes();
            return (bytes[0] & 0xfe) == 0xfc;
        }

        return false;
    }

    private static bool IsMulticastV4(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        var first = address.GetAddressBytes()[0];
        return first >= 224 && first <= 239;
    }
}
