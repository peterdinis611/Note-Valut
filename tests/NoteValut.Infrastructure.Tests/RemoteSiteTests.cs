using NoteValut.Application.Common;
using NoteValut.Infrastructure.Services;

namespace NoteValut.Infrastructure.Tests;

public class RemoteSiteTests
{
    [Fact]
    public void Public_https_ip_is_accepted()
    {
        var uri = RemoteSite.Require("https://1.1.1.1/v1", "bad", allowLocalHttp: false);
        Assert.Equal("1.1.1.1", uri.Host);
        Assert.Equal("https://1.1.1.1/rest/api", RemoteSite.Combine(uri, "/rest/api"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-url")]
    [InlineData("ftp://example.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://user:pass@1.1.1.1")]
    [InlineData("http://1.1.1.1")]
    [InlineData("https://127.0.0.1")]
    [InlineData("https://localhost")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    [InlineData("https://metadata.google.internal")]
    [InlineData("https://service.internal")]
    [InlineData("https://10.0.0.8")]
    [InlineData("https://192.168.1.20")]
    [InlineData("https://172.16.0.4")]
    [InlineData("https://100.64.1.1")]
    public void Dangerous_or_invalid_addresses_are_rejected(string raw)
    {
        var error = Assert.Throws<ValidationException>(() => RemoteSite.Require(raw, "Enter a site address.", allowLocalHttp: false));
        Assert.Equal("Enter a site address.", error.Message);
    }

    [Fact]
    public void Local_http_is_allowed_only_when_requested()
    {
        var uri = RemoteSite.Require("http://127.0.0.1:11434", "bad", allowLocalHttp: true);
        Assert.True(uri.IsLoopback);

        Assert.Throws<ValidationException>(() => RemoteSite.Require("http://127.0.0.1:11434", "bad", allowLocalHttp: false));
        Assert.Throws<ValidationException>(() => RemoteSite.Require("http://localhost:11434", "bad", allowLocalHttp: false));
    }

    [Fact]
    public void Link_local_addresses_are_rejected()
    {
        Assert.Throws<ValidationException>(() => RemoteSite.Require("https://169.254.1.1", "bad", allowLocalHttp: true));
    }
}
