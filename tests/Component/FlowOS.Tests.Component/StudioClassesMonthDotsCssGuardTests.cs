// SPDX-License-Identifier: Apache-2.0
using Xunit;

namespace FlowOS.Tests.Component;

// #13763 (D52-K32) — a day is marked by dots below 1024px and by bars from there. bUnit sees no CSS, so the stylesheet is read.
public sealed class StudioClassesMonthDotsCssGuardTests
{
    [Fact]
    public void BelowTheDesktop_ADayCarriesDots_AndTheBarsStayOutsideThatBlock()
    {
        var css = Read();
        var start = css.IndexOf("@media (max-width: 1023.98px)", css.IndexOf(".cls-month-lines {", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.True(start > 0);
        var phone = css[start..css.IndexOf("@media", start + 1, StringComparison.Ordinal)];

        Assert.Matches(@"\.cls-month-lines\s*\{\s*flex-direction:\s*row", phone);
        Assert.Matches(@"\.cls-month-line\s*\{\s*width:\s*4px", phone);
        Assert.Matches(@"\.cls-month-cell\s*\{\s*height:\s*44px", phone);
        Assert.Matches(@"\.cls-month-line\s*\{[^}]*height:\s*4px", css[..start]);
        Assert.DoesNotMatch(@"\.cls-month-line\s*\{[^}]*width:\s*4px", css[..start]);
    }

    private static string Read()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir!.FullName, "src", "Web", "FlowOS.Web.UI", "Components", "Pages", "Public", "SpaceClassesView.razor.css"));
    }
}
