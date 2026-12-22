using System.IO.Compression;
using System.Text;
using NoteValut.Application.Common;
using NoteValut.Application.Validation;

namespace NoteValut.Domain.Tests;

public class WidgetPackageTests
{
    [Fact]
    public void Zip_assembles_script_css_and_name()
    {
        using var zip = Zip(
            ("widget.json", """{"name":"Open tasks","entry":"widget.js"}"""),
            ("widget.js", "function render(vault) { return `<p>${vault.openTasks}</p>`; }"),
            ("widget.css", "p { letter-spacing: .04em; }"));

        var packed = WidgetPackage.Unpack(zip);

        Assert.Equal("Open tasks", packed.Name);
        Assert.Contains("function render(vault)", packed.Source);
        Assert.Contains("letter-spacing", packed.Source);
        Assert.Contains("data-nv-widget", packed.Source);
    }

    [Fact]
    public void Zip_builds_render_from_html()
    {
        using var zip = Zip(("index.html", "<p>Vault</p>"));
        var packed = WidgetPackage.Unpack(zip);
        Assert.Contains("function render(vault)", packed.Source);
        Assert.Contains("<p>Vault</p>", packed.Source);
    }

    [Fact]
    public void Zip_rejects_path_escape()
    {
        using var zip = Zip(("../widget.js", "function render() { return ''; }"));
        var error = Assert.Throws<ValidationException>(() => WidgetPackage.Unpack(zip));
        Assert.Contains("unsafe path", error.Message);
    }

    [Fact]
    public void Zip_rejects_disallowed_files()
    {
        using var zip = Zip(("widget.exe", "nope"));
        var error = Assert.Throws<ValidationException>(() => WidgetPackage.Unpack(zip));
        Assert.Contains(".js, .css, .html, and .json", error.Message);
    }

    [Fact]
    public void Zip_needs_script_or_html()
    {
        using var zip = Zip(("widget.css", "p { color: red; }"));
        var error = Assert.Throws<ValidationException>(() => WidgetPackage.Unpack(zip));
        Assert.Contains(".js or .html", error.Message);
    }

    [Fact]
    public void Zip_rejects_script_tags_in_source()
    {
        using var zip = Zip(("widget.js", "function render() { return '<script>alert(1)</script>'; }"));
        var error = Assert.Throws<ValidationException>(() => WidgetPackage.Unpack(zip));
        Assert.Contains("script tag", error.Message);
    }

    private static MemoryStream Zip(params (string Name, string Body)[] files)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var file in files)
            {
                var entry = archive.CreateEntry(file.Name);
                using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
                writer.Write(file.Body);
            }
        }

        stream.Position = 0;
        return stream;
    }
}
