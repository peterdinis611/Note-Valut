using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;
using NoteValut.Application.Abstractions;
using NoteValut.Application.Dtos;

namespace NoteValut.Infrastructure.Services;

public sealed class OsvService(IHttpClientFactory http, IMemoryCache cache) : IOsvService
{
    private static readonly Dictionary<string, string> Ecosystems = new(StringComparer.OrdinalIgnoreCase)
    {
        ["npm"] = "npm",
        ["nuget"] = "NuGet",
        ["pypi"] = "PyPI",
        ["go"] = "Go",
        ["cargo"] = "crates.io",
        ["maven"] = "Maven"
    };

    private static readonly Regex AdvisoryId = new(
        @"^(CVE-\d{4}-\d{4,}|GHSA-[0-9a-z]{4}-[0-9a-z]{4}-[0-9a-z]{4}|OSV-\d{4}-\d+|PYSEC-\d{4}-\d+|RUSTSEC-\d{4}-\d+|GO-\d{4}-\d+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex PackageName = new(
        @"^[@A-Za-z0-9._:+/-]{1,80}$",
        RegexOptions.CultureInvariant);

    private static readonly Regex VersionName = new(
        @"^[A-Za-z0-9._+-]{1,40}$",
        RegexOptions.CultureInvariant);

    public async Task<OsvLookupDto> QueryAsync(OsvQuery query, CancellationToken ct = default)
    {
        var ecosystemKey = Ecosystems.ContainsKey(query.Ecosystem) ? query.Ecosystem.Trim().ToLowerInvariant() : "npm";
        var ecosystem = Ecosystems[ecosystemKey];
        var package = FeedLink.Clip(query.Package, 80);
        var version = FeedLink.Clip(query.Version, 40);

        if (string.IsNullOrWhiteSpace(package))
        {
            return Empty(ecosystemKey, package, version);
        }

        if (AdvisoryId.IsMatch(package))
        {
            var id = package.StartsWith("CVE-", StringComparison.OrdinalIgnoreCase)
                ? package.ToUpperInvariant()
                : package;
            return await LookupIdAsync(id, ecosystemKey, query.Refresh, ct);
        }

        if (!PackageName.IsMatch(package))
        {
            throw new InvalidOperationException("Enter a package name or advisory id.");
        }

        if (!string.IsNullOrWhiteSpace(version) && !VersionName.IsMatch(version))
        {
            throw new InvalidOperationException("Enter a package version.");
        }

        var key = $"osv:{ecosystem}:{package.ToLowerInvariant()}:{version.ToLowerInvariant()}";
        if (!query.Refresh && cache.TryGetValue(key, out OsvLookupDto? cached) && cached is not null)
        {
            return cached;
        }

        var client = http.CreateClient("Osv");
        try
        {
            object body = string.IsNullOrWhiteSpace(version)
                ? new { package = new { name = package, ecosystem } }
                : new { package = new { name = package, ecosystem }, version };
            using var response = await client.PostAsJsonAsync("v1/query", body, ct);
            response.EnsureSuccessStatusCode();
            var payload = await response.Content.ReadFromJsonAsync<OsvResponse>(ct) ?? new OsvResponse();
            var items = (payload.Vulns ?? [])
                .Select(vuln => Map(vuln, package))
                .Where(vuln => vuln is not null)
                .Cast<OsvVulnDto>()
                .Take(20)
                .ToList();
            var result = new OsvLookupDto
            {
                Ecosystem = ecosystemKey,
                Package = package,
                Version = string.IsNullOrWhiteSpace(version) ? null : version,
                Items = items
            };
            cache.Set(key, result, TimeSpan.FromMinutes(10));
            return result;
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or NotSupportedException)
        {
            throw new InvalidOperationException("OSV could not be loaded.", ex);
        }
    }

    private async Task<OsvLookupDto> LookupIdAsync(string id, string ecosystem, bool refresh, CancellationToken ct)
    {
        var key = $"osv:id:{id.ToLowerInvariant()}";
        if (!refresh && cache.TryGetValue(key, out OsvLookupDto? cached) && cached is not null)
        {
            return cached;
        }

        var client = http.CreateClient("Osv");
        try
        {
            using var response = await client.GetAsync($"v1/vulns/{Uri.EscapeDataString(id)}", ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new OsvLookupDto
                {
                    Ecosystem = ecosystem,
                    Package = id,
                    Items = []
                };
            }

            response.EnsureSuccessStatusCode();
            var vuln = await response.Content.ReadFromJsonAsync<OsvVuln>(ct);
            var mapped = vuln is null ? null : Map(vuln, null);
            var result = new OsvLookupDto
            {
                Ecosystem = ecosystem,
                Package = id,
                Items = mapped is null ? [] : [mapped]
            };
            cache.Set(key, result, TimeSpan.FromMinutes(10));
            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or NotSupportedException)
        {
            throw new InvalidOperationException("OSV could not be loaded.", ex);
        }
    }

    private static OsvLookupDto Empty(string ecosystem, string package, string version) => new()
    {
        Ecosystem = ecosystem,
        Package = package,
        Version = string.IsNullOrWhiteSpace(version) ? null : version,
        Items = []
    };

    private static OsvVulnDto? Map(OsvVuln vuln, string? package)
    {
        if (string.IsNullOrWhiteSpace(vuln.Id))
        {
            return null;
        }

        var aliases = (vuln.Aliases ?? [])
            .Where(alias => !string.IsNullOrWhiteSpace(alias) && !string.Equals(alias, vuln.Id, StringComparison.OrdinalIgnoreCase))
            .Take(3)
            .ToList();
        var title = FirstText(vuln.Summary, vuln.Details, aliases.FirstOrDefault(), vuln.Id);
        DateTimeOffset? modified = DateTimeOffset.TryParse(vuln.Modified, out var parsed) ? parsed : null;

        return new OsvVulnDto
        {
            Id = vuln.Id,
            Title = title,
            Href = $"https://osv.dev/vulnerability/{Uri.EscapeDataString(vuln.Id)}",
            Severity = ReadSeverity(vuln),
            Aliases = aliases,
            Fixed = ReadFixed(vuln, package),
            Modified = modified
        };
    }

    private static string FirstText(params string?[] values)
    {
        foreach (var value in values)
        {
            var text = value?.Trim();
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text.Length <= 180 ? text : text[..177] + "…";
            }
        }

        return "Advisory";
    }

    private static string? ReadSeverity(OsvVuln vuln)
    {
        var label = vuln.DatabaseSpecific?.Severity?.Trim();
        if (!string.IsNullOrWhiteSpace(label))
        {
            return label.ToUpperInvariant();
        }

        return vuln.Severity?.FirstOrDefault()?.Type;
    }

    private static string? ReadFixed(OsvVuln vuln, string? package)
    {
        var affected = vuln.Affected ?? [];
        var match = string.IsNullOrWhiteSpace(package)
            ? affected.FirstOrDefault()
            : affected.FirstOrDefault(item => string.Equals(item.Package?.Name, package, StringComparison.OrdinalIgnoreCase))
              ?? affected.FirstOrDefault();

        return match?.Ranges?
            .SelectMany(range => range.Events ?? [])
            .Select(item => item.Fixed)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
    }

    private sealed class OsvResponse
    {
        public List<OsvVuln>? Vulns { get; set; }
    }

    private sealed class OsvVuln
    {
        public string? Id { get; set; }
        public string? Summary { get; set; }
        public string? Details { get; set; }
        public List<string>? Aliases { get; set; }
        public string? Modified { get; set; }
        public List<OsvSeverity>? Severity { get; set; }
        [JsonPropertyName("database_specific")]
        public OsvDatabase? DatabaseSpecific { get; set; }
        public List<OsvAffected>? Affected { get; set; }
    }

    private sealed class OsvSeverity
    {
        public string? Type { get; set; }
        public string? Score { get; set; }
    }

    private sealed class OsvDatabase
    {
        public string? Severity { get; set; }
    }

    private sealed class OsvAffected
    {
        public OsvPackage? Package { get; set; }
        public List<OsvRange>? Ranges { get; set; }
    }

    private sealed class OsvPackage
    {
        public string? Name { get; set; }
    }

    private sealed class OsvRange
    {
        public List<OsvEvent>? Events { get; set; }
    }

    private sealed class OsvEvent
    {
        public string? Fixed { get; set; }
    }
}
