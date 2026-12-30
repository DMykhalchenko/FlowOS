using FlowOS.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

public sealed class AssetVersionTests
{
    [Fact]
    public void Token_ChangesWhenAHandLinkedAssetChanges()
    {
        var root = NewWebRoot();
        try
        {
            WriteAsset(root, "css/app.css", "body{color:red}");
            AssetVersionStamp.Initialize(MakeEnv(root));
            var before = AssetVersion.Current;

            WriteAsset(root, "css/app.css", "body{color:blue}");
            AssetVersionStamp.Initialize(MakeEnv(root));
            var after = AssetVersion.Current;

            Assert.NotEqual(before, after);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    // #4752 — the previous token folded a hand-typed ten-file list, and eight of the js/ files
    // service-worker.js actually caches (plus every icon/font) were never on it: a fix to one of
    // them never bumped CACHE_NAME and never reached a returning visitor. This asserts the token
    // covers a file that was never on that old list, so a future addition under a versioned
    // directory cannot silently repeat the gap.
    [Fact]
    public void Token_ChangesWhenAFileNotOnTheOldHandTypedListChanges()
    {
        var root = NewWebRoot();
        try
        {
            WriteAsset(root, "js/circuit-reconnect.js", "console.log('a')");
            AssetVersionStamp.Initialize(MakeEnv(root));
            var before = AssetVersion.Current;

            WriteAsset(root, "js/circuit-reconnect.js", "console.log('b')");
            AssetVersionStamp.Initialize(MakeEnv(root));
            var after = AssetVersion.Current;

            Assert.NotEqual(before, after);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    // Same claim, for a file that did not exist when the fixture directory was first written — the
    // token must react to the directory's cached set growing, not just to a known file's bytes
    // changing, which is what a fixed file list cannot do.
    [Fact]
    public void Token_ChangesWhenANewFileIsAddedUnderAVersionedDirectory()
    {
        var root = NewWebRoot();
        try
        {
            WriteAsset(root, "css/app.css", "body{color:red}");
            AssetVersionStamp.Initialize(MakeEnv(root));
            var before = AssetVersion.Current;

            WriteAsset(root, "icons/icon-192.png", "not-really-a-png");
            AssetVersionStamp.Initialize(MakeEnv(root));
            var after = AssetVersion.Current;

            Assert.NotEqual(before, after);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Token_IsStable_WhenAssetsAreUnchanged()
    {
        var root = NewWebRoot();
        try
        {
            WriteAsset(root, "css/app.css", "body{color:red}");
            WriteAsset(root, "FlowOS.Web.styles.css", ".x{display:none}");

            AssetVersionStamp.Initialize(MakeEnv(root));
            var first = AssetVersion.Current;
            AssetVersionStamp.Initialize(MakeEnv(root));
            var second = AssetVersion.Current;

            Assert.Equal(first, second);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    // #13884 — the point of a version per file: a release that touches one file leaves the address of every other one alone.
    [Fact]
    public void AFilesOwnVersion_ChangesWithThatFile_AndWithNoOther()
    {
        var root = NewWebRoot();
        try
        {
            WriteAsset(root, "css/app.css", "body{color:red}");
            WriteAsset(root, "js/theme.js", "var a = 1;");
            WriteAsset(root, "favicon-dark-32.png", "dark");

            AssetVersionStamp.Initialize(MakeEnv(root));
            var (css, script, icon) = (AssetVersion.Of("css/app.css"), AssetVersion.OfScript("theme"), AssetVersion.Of("favicon-dark-32.png"));

            WriteAsset(root, "css/app.css", "body{color:blue}");
            AssetVersionStamp.Initialize(MakeEnv(root));

            Assert.NotEqual(css, AssetVersion.Of("css/app.css"));
            Assert.Equal(script, AssetVersion.OfScript("theme"));
            Assert.Equal(icon, AssetVersion.Of("favicon-dark-32.png"));
            Assert.Equal(3, new HashSet<string> { css, script, icon }.Count);
            Assert.Equal(AssetVersion.Current, AssetVersion.Of("js/not-there.js"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string NewWebRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "flowos-assetver-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void WriteAsset(string root, string relative, string content)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static IWebHostEnvironment MakeEnv(string webRoot) =>
        new FakeWebHostEnvironment { WebRootPath = webRoot, WebRootFileProvider = new PhysicalFileProvider(webRoot) };

    private sealed class FakeWebHostEnvironment : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "FlowOS.Web";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }
}
