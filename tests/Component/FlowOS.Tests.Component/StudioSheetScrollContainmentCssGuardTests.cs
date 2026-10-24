// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #8457 — the phone sheets over /s/{Slug} (StudioSheetFrame) are CSS-only on a flowing page whose html/body are
// unlocked (LandingLayout). In an in-app browser (Instagram) a drag in the sheet scrolled the page behind it.
public sealed class StudioSheetScrollContainmentCssGuardTests
{
    [Fact]
    public void Sheet_ContainsItsOverscroll_AndScrimTakesNoTouchScroll()
    {
        var css = Read("Components", "Pages", "Public", "StudioSheetFrame.razor.css");
        Assert.Matches(new Regex(@"\.shs\s*\{[^}]*overscroll-behavior:\s*contain"), css);
        Assert.Matches(new Regex(@"\.shs-scrim\s*\{[^}]*touch-action:\s*none"), css);
    }

    [Fact]
    public void DocumentScroll_IsLockedOnPhone_WhileASheetIsUp()
    {
        var css = Read("wwwroot", "css", "app.css");
        Assert.Matches(new Regex(@"@media\s*\(max-width:\s*47\.99rem\)\s*\{\s*html:has\(body \.shs-scrim\),\s*body:has\(\.shs-scrim\)\s*\{[^}]*overflow:\s*hidden"), css);
    }

    private static string Read(params string[] parts)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        var text = File.ReadAllText(Path.Combine([dir!, "src", "Web", "FlowOS.Web", .. parts]));
        return Regex.Replace(text, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
