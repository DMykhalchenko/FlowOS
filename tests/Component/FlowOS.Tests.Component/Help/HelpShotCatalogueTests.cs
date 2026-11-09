using FlowOS.Web.Help;
using Microsoft.Extensions.FileProviders;
using Xunit;

namespace FlowOS.Tests.Component.Help;

// The manifest is written by the capture run (tests/UI); the page reads it. The contract between the two is the file, so it is tested as a file.
public sealed class HelpShotCatalogueTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("help-shots").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Manifest => Path.Combine(_root, "help", "shots", "manifest.json");

    private void Write(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Manifest)!);
        File.WriteAllText(Manifest, json);
    }

    [Fact]
    public void WithoutAManifest_ThereAreNoPicturesAndNoWindow()
    {
        using var files = new PhysicalFileProvider(_root);
        var catalogue = new WebRootHelpShotCatalogue(files);

        Assert.Null(catalogue.Window);
        Assert.Empty(catalogue.For("create-series", 1));
    }

    [Fact]
    public void ReadsTheShotsOfAStep_WithTheRectangleOfTheMarkedControl()
    {
        Write("""
            {"window":"2026-W46","shots":[
              {"slug":"create-series","step":1,"width":390,"theme":"light","file":"create-series/1-390-light.png","imageWidth":390,"imageHeight":390,"marker":{"x":300,"y":60,"width":44,"height":44}},
              {"slug":"create-series","step":1,"width":1440,"theme":"dark","file":"create-series/1-1440-dark.png","imageWidth":600,"imageHeight":400,"marker":{"x":10,"y":20,"width":30,"height":30}},
              {"slug":"create-series","step":2,"width":390,"theme":"light","file":"create-series/2-390-light.png","imageWidth":390,"imageHeight":390,"marker":{"x":1,"y":2,"width":3,"height":4}}
            ]}
            """);
        using var files = new PhysicalFileProvider(_root);
        var catalogue = new WebRootHelpShotCatalogue(files);

        Assert.Equal("2026-W46", catalogue.Window);
        var step1 = catalogue.For("create-series", 1);
        Assert.Equal(2, step1.Count);
        Assert.Equal(new HelpShotMarker(300, 60, 44, 44), step1.Single(s => s.Width == 390).Marker);
        Assert.Equal("dark", step1.Single(s => s.Width == 1440).Theme);
        Assert.Single(catalogue.For("create-series", 2));
        Assert.Empty(catalogue.For("create-series", 3));
        Assert.Empty(catalogue.For("other", 1));
    }

    [Fact]
    public void ABrokenManifest_IsNoPicturesYet_NotAnError()
    {
        Write("{ this is not json");
        using var files = new PhysicalFileProvider(_root);
        var catalogue = new WebRootHelpShotCatalogue(files);

        Assert.Empty(catalogue.For("create-series", 1));
    }

    [Fact]
    public void ANewerManifest_IsReadWithoutARestart()
    {
        Write("""{"window":"2026-W45","shots":[]}""");
        using var files = new PhysicalFileProvider(_root);
        var catalogue = new WebRootHelpShotCatalogue(files);
        Assert.Equal("2026-W45", catalogue.Window);

        Write("""{"window":"2026-W46","shots":[]}""");
        File.SetLastWriteTimeUtc(Manifest, new DateTime(2031, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.Equal("2026-W46", catalogue.Window);
    }
}
