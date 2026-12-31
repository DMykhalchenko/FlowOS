// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #9032 (boards PractitionersPhone, Practitioners) — the free-window range «12:00–18:00» ran over the title in a 64px time column.
// A card that carries a range draws the range at 14px/700 in an 84px column; the 64px column is for a single time.
// CSS-source guards: the measurement is live at 390 and 1440 px; this stops the old column coming back.
public sealed class CatalogCardRangeRowCssGuardTests
{
    [Fact]
    public void ACardWithARange_GivesEveryRowAnEightyFourPixelTimeColumn()
    {
        var css = ReadCss("src", "Web", "FlowOS.Web.UI", "Components", "Pages", "Public", "CatalogCard.razor.css");

        Assert.Contains("grid-template-columns: 84px 1fr auto", Rule(css, @"\.cc-rows--range\s+\.cc-row\s*\{"));
    }

    [Fact]
    public void TheRange_IsFourteenPixels_AndASingleTimeKeepsItsSixteen()
    {
        var css = ReadCss("src", "Web", "FlowOS.Web.UI", "Components", "Pages", "Public", "CatalogCard.razor.css");

        Assert.Contains("font-size: 14px", Rule(css, @"\.cc-time--range\s*\{"));
        Assert.Contains("16px", Rule(css, @"\n\.cc-time\s*\{"));
        Assert.Contains("white-space: nowrap", Rule(css, @"\n\.cc-time\s*\{"));
        Assert.Contains("grid-template-columns: 64px 1fr auto", Rule(css, @"\n\.cc-row\s*\{"));
    }

    private static string Rule(string css, string selectorPattern)
    {
        var m = Regex.Match(css, selectorPattern + @"(?<body>[^}]*)\}");
        Assert.True(m.Success, $"CSS rule '{selectorPattern}' not found");
        return m.Groups["body"].Value;
    }

    private static string ReadCss(params string[] path)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        return Regex.Replace(File.ReadAllText(Path.Combine([dir!, .. path])), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
