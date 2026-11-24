using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #7544 (DEC-299 item 3): what the web manifest must list and the contrast the mark must keep on its paper. The pixels are made by scripts/tooling/app-icons.py from ONE source
// (`python3 scripts/tooling/app-icons.py --check` says whether the files on disk still match it); this guard holds the parts a .NET test can read as text.
public sealed class AppIconManifestGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static string Path(string relative) => System.IO.Path.Combine(RepoRoot, relative);

    [Fact]
    public void Manifest_HasAnId_AndListsAnyMaskableAndMonochromeIcons_EachFileExisting()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path("src/Web/FlowOS.Web/wwwroot/manifest.webmanifest")));
        var root = doc.RootElement;

        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("id").GetString()));

        var purposes = root.GetProperty("icons").EnumerateArray().Select(i => i.GetProperty("purpose").GetString()).ToArray();
        Assert.Contains("any", purposes);
        Assert.Contains("maskable", purposes);
        Assert.Contains("monochrome", purposes);

        foreach (var icon in root.GetProperty("icons").EnumerateArray())
            Assert.True(File.Exists(Path("src/Web/FlowOS.Web/wwwroot/" + icon.GetProperty("src").GetString())), icon.GetProperty("src").GetString());
    }

    // The mark on its paper: DEC-299 asks for at least 4.5:1 (it was 3.59 before the colour moved to #4f6a33).
    [Fact]
    public void TheMarkColour_KeepsAtLeast4Point5To1_OnThePaper_AndOnTheDarkGround_InTheGenerator()
    {
        var script = File.ReadAllText(Path("scripts/tooling/app-icons.py"));

        double Contrast(string a, string b)
        {
            static double Lum(string hex)
            {
                double Channel(int shift)
                {
                    var c = int.Parse(hex[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture) >> shift & 0xFF;
                    var s = c / 255d;
                    return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
                }

                return 0.2126 * Channel(16) + 0.7152 * Channel(8) + 0.0722 * Channel(0);
            }

            var (hi, lo) = (Math.Max(Lum(a), Lum(b)), Math.Min(Lum(a), Lum(b)));
            return (hi + 0.05) / (lo + 0.05);
        }

        string Constant(string name) => Regex.Match(script, name + @"\s*=\s*[""'](#[0-9a-fA-F]{6})[""']").Groups[1].Value;

        Assert.Equal("#4f6a33", Constant("MARK"));
        Assert.True(Contrast(Constant("MARK"), Constant("PAPER")) >= 4.5, "the mark on its paper");
        Assert.True(Contrast(Constant("DARK_MARK"), Constant("DARK_BG")) >= 4.5, "the dark favicon's mark on its ground");
    }

    // The one source and the files it makes are all there; the 16 px favicon is a different drawing from the 32 px one (no outer ring), so the two files are not the same bytes.
    [Fact]
    public void TheIconFiles_AreMadeFromOneSource_AndTheSixteenPixelFaviconIsItsOwnDrawing()
    {
        Assert.True(File.Exists(Path("scripts/tooling/app-icons/flow-mark.path")));
        foreach (var file in new[] { "favicon-16.png", "favicon-32.png", "favicon-dark-16.png", "favicon.ico", "apple-touch-icon.png", "icons/icon-192.png", "icons/icon-512.png", "icons/icon-maskable-192.png", "icons/icon-maskable-512.png", "icons/icon-monochrome-512.png" })
            Assert.True(File.Exists(Path("src/Web/FlowOS.Web/wwwroot/" + file)), file);

        var script = File.ReadAllText(Path("scripts/tooling/app-icons.py"));
        // Written without depending on the formatter's quotes or line breaks (ruff format runs at commit).
        Assert.Matches(@"favicon\{tag\}-16\.png[""'],\s*16,\s*svg\(\s*16,\s*rounded\(16,\s*[0-9.]+,\s*bg\)\s*\+\s*mark\(BLADES", script);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(System.IO.Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
