using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #5498 / #7570 — the mark moved to the shared desktop frame (`.pub-desk-mark-img`); the rule is unchanged. Owner ruling 2026-09-09, reversing #4086's "never cover" stance. The reported symptom (a
// studio's uploaded mark rendering visibly smaller than its 96px slot, with a plain-colour margin on
// every side) traced to `.pub-desk-mark-img`'s own `padding: 14%` + `object-fit: contain` — carried over
// unchanged from the mockup's placeholder SVG glyph styling, which needed breathing room around an
// icon, but never suited a real uploaded photo. The upload-time crop was cleared first: FlowUpload's
// `CropShape.Square` step geometrically guarantees the confirmed bytes always cover the destination
// frame (`crop-geometry.js`'s `cover()` floor, guarded by `CropGeometryTests`), so this render-side CSS
// guard is the actual regression net — a reader cannot re-introduce the pad-and-contain treatment
// without this test naming exactly why it was removed.
public sealed class StudioPublicHomeMarkFillCssGuardTests
{
    [Fact]
    public void MarkImage_FillsItsSlot_CoverNotContain()
    {
        var css = ReadCss();

        var rule = Regex.Match(css, @"\.pub-desk-mark-img\s*\{(?<body>.*?)\n\}", RegexOptions.Singleline);
        Assert.True(rule.Success, "PublicDeskFrame.razor.css has no .pub-desk-mark-img rule — the studio mark's fill treatment is gone.");

        // Strip comments first — the rule's own explanatory comment names "padding" in prose, and a
        // naive substring check on the raw body would fail on its own regression note.
        var body = Regex.Replace(rule.Groups["body"].Value, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
        Assert.Contains("object-fit: cover", body);
        Assert.DoesNotContain("object-fit: contain", body);
        Assert.DoesNotContain("padding", body);
    }

    private static string ReadCss()
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI",
            "Components", "Shared", "PublicDeskFrame.razor.css");
        Assert.True(File.Exists(path), $"PublicDeskFrame.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
