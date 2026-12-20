// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K10e (owner 07.11): the labels of a view switch never shift and one raised pill glides. The chosen label turns 700 while the rest are 600, and the word grew wider — the neighbour and the pill moved. Now every column is as wide
// as the widest label in bold (an invisible 700 copy in the same cell), the pill is a layer of its own placed from the chosen index, and nothing about it needs an inline style.
public sealed class FlowSegmentedGlideCssGuardTests
{
    [Fact]
    public void EveryLabel_ReservesItsBoldWidth_InEqualColumns()
    {
        var css = Css();

        Assert.Matches(@"\.seg:not\(\.seg-filled\):not\(\.seg-tabs\)\s*\{[^}]*display:\s*inline-grid;[^}]*grid-auto-columns:\s*1fr;", css);
        Assert.Matches(@"\.seg-item::before\s*\{[^}]*content:\s*attr\(data-text\) attr\(data-count\);[^}]*grid-area:\s*1 / 1;[^}]*font-weight:\s*700;[^}]*visibility:\s*hidden;", css);
        Assert.Contains("data-text=\"@Items[idx]\"", Razor());
    }

    // #10385 / D52-C13 — a phone draws no count beside a label, and the bold copy that reserves the column width drops it too, so the four-cell directory switch fits a 360 px screen.
    [Fact]
    public void OnAPhone_TheCountIsHidden_AndTheReservedWidthIsTheLabelAlone()
    {
        var phone = Regex.Match(Css(), @"@media \(max-width: 599px\)\s*\{(.*?)\n\}", RegexOptions.Singleline).Groups[1].Value;

        Assert.Contains(".seg-count { display: none; }", phone);
        Assert.Matches(@"\.seg-item::before\s*\{\s*content:\s*attr\(data-text\);\s*\}", phone);
    }

    [Fact]
    public void ThePill_IsALayerPlacedFromTheChosenIndex_AndGlidesWithoutATransform()
    {
        var css = Css();
        var pill = Regex.Match(css, @"\.seg-pill\s*\{([^}]*)\}").Groups[1].Value;

        Assert.Contains("box-shadow: var(--key-raise)", pill);
        Assert.Contains("left: var(--seg-x)", pill);
        Assert.Contains("--seg-x: calc(4px + var(--seg-i)", css);   // #10923: the measured place first, the equal slot as the first frame
        Assert.Contains("width: var(--seg-w)", pill);
        Assert.Contains("transition: left var(--dur-panel) var(--ease-spring)", pill);   // not a transform: its face is a fixed gradient, and a fixed background under a transform is drawn from the element (D52-K6e)
        Assert.DoesNotContain("transform", pill);
        Assert.Matches(@"--seg-i:\s*5;", css);
        Assert.DoesNotContain("style=", Razor());   // a CSP-safe pill: the index reaches CSS through :has(), not an inline style
        Assert.Matches(@"@media \(prefers-reduced-motion: reduce\)\s*\{[^@]*\.seg-pill\s*\{\s*transition:\s*none;", css);
        Assert.Matches(@"\.seg:not\(\.seg-filled\):not\(\.seg-tabs\) \.seg-item\.seg-on\s*\{(?![^}]*box-shadow)", css);
    }

    private static string Css() => Regex.Replace(Read("FlowSegmented.razor.css"), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

    private static string Razor() => Read("FlowSegmented.razor");

    private static string Read(string file)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(WebSources.Resolve(Path.Combine(dir!, "src", "Web", "FlowOS.Web", "Components", "Shared", file)));
    }
}
