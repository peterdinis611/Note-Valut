using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace NoteValut.Web.Tests;

public class StaticAssetCompressionTests : IClassFixture<NoteValutAppFactory>
{
    private readonly NoteValutAppFactory _factory;

    public StaticAssetCompressionTests(NoteValutAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Stylesheet_is_compressed_when_the_browser_asks()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        client.DefaultRequestHeaders.AcceptEncoding.Clear();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/app.css");
        request.Headers.TryAddWithoutValidation("Accept-Encoding", "gzip");

        using var response = await client.SendAsync(request);
        var bytes = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("gzip", response.Content.Headers.ContentEncoding);
        Assert.True(bytes.Length < 120_000, $"Compressed app.css was {bytes.Length} bytes.");
        Assert.Equal(0x1f, bytes[0]);
        Assert.Equal(0x8b, bytes[1]);
    }
}
