// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K6c (owner 07.11): the face of a raised or pressed surface is the page gradient at its own place. The flat --key-face was one colour on a gradient page: lighter than the background at the top (the «засвіт»),
// darker at the bottom. A component paints --key-face-fill, never the flat colour; iOS WebKit, which ignores fixed attachment, gets the colour of the zone.
public sealed class KeyFacePageGradientCssGuardTests
{
    [Fact]
    public void Theme_DeclaresTheFaceAsThePageGradient_PerTheme_WithAnIosZoneFallback()
    {
        var theme = Read("src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css");

        Assert.Equal(2, Regex.Matches(theme, @"--key-face-fill:\s*var\(--bg-grad\) 0 0 / 100vw 100dvh fixed;").Count);
        Assert.Equal(2, Regex.Matches(theme, @"--key-face-head:\s*#[0-9a-f]{6};").Count);
        Assert.Equal(2, Regex.Matches(theme, @"--key-face-dock:\s*var\(--bg-bottom\);").Count);
        Assert.Matches(@"@supports \(-webkit-touch-callout: none\)\s*\{[^@]*--key-face-fill:\s*var\(--key-face-head\);[^@]*--key-face-fill-dock:\s*var\(--key-face-dock\);", theme);
    }

    [Fact]
    public void NoComponent_PaintsTheFlatKeyFaceAsABackground()
    {
        var web = Path.Combine(Root(), "src", "Web", "FlowOS.Web");
        var offenders = WebSources.Enumerate(web, "*.razor.css", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f => Path.GetFileName(f) is not ("LauncherSheet.razor.css" or "PersonCard.razor.css" or "PersonSheet.razor.css" or "FlowMasterDetail.razor.css" or "FlowRail.razor.css"))   // D52-K6e: keys on their own plate take the plate's flat colour — see the theory below
            .SelectMany(f => File.ReadAllLines(f).Select((l, i) => (File: Path.GetRelativePath(web, f), Line: i + 1, Text: l)))
            .Where(r => IsFlatFacePaint(r.Text))
            .Select(r => $"{r.File}:{r.Line}: {r.Text.Trim()}")
            .ToList();

        Assert.True(offenders.Count == 0, $"A key, pill or plate paints var(--key-face-fill) (D52-K6c); the flat --key-face is not a background. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Theory]
    [InlineData("LauncherSheet.razor.css")]
    [InlineData("PersonCard.razor.css")]
    [InlineData("PersonSheet.razor.css")]
    [InlineData("FlowMasterDetail.razor.css")]
    [InlineData("FlowRail.razor.css")]
    public void KeysAndTilesOnTheirOwnPlate_TakeThePlatesColour_NotTheFixedPageGradient(string file)
    {
        // D52-K6e: the face of a surface is the surface directly under it. A plate that slides in under a transform draws a fixed gradient from its own top, so every tile showed the top of the page (dark) over the window's height.
        var css = Regex.Replace(Read("src", "Web", "FlowOS.Web", "Components", "Shared", file), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        Assert.DoesNotContain("--key-face-fill", css);
    }

    [Fact]
    public void PlateGuard_CanSayNo()
    {
        Assert.Contains("--key-face-fill", Regex.Replace(".tile { background: var(--key-face-fill); } /* x */", @"/\*.*?\*/", string.Empty, RegexOptions.Singleline));
    }

    [Fact]
    public void Detector_RefusesTheFlatFace_AndAcceptsTheFillAndTheRings()
    {
        Assert.True(IsFlatFacePaint("    background: var(--key-face);"));
        Assert.True(IsFlatFacePaint("    background: linear-gradient(a, b), var(--key-face);"));
        Assert.False(IsFlatFacePaint("    background: var(--key-face-fill);"));
        Assert.False(IsFlatFacePaint("    background: var(--key-face-fill-dock, var(--key-face-fill));"));
        Assert.False(IsFlatFacePaint("    border: 2px solid var(--key-face);"));
        Assert.False(IsFlatFacePaint("    box-shadow: 0 0 0 2px var(--key-face);"));
    }

    private static bool IsFlatFacePaint(string line) =>
        Regex.IsMatch(line, @"^\s*background(-color)?\s*:[^;]*var\(--key-face\)");

    private static string Root()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return dir!;
    }

    private static string Read(params string[] path) => File.ReadAllText(WebSources.Resolve(Path.Combine([Root(), .. path])));
}
