// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #11547 — the tree column of a platform list page scrolls by itself, and its last entry came to rest under the dock's fade (1440x900: it ended at 871 px under a fade whose top is at 728). It is a resting body, so it reserves the
// dock's footprint and its fade (--dock-fade-h, radzen-theme.css). bUnit has no layout, so the rule is read as text.
public sealed class PlatformTreeDockFadeTests
{
    [Fact]
    public void TheTreeColumnThatScrollsByItself_ReservesTheDockAndItsFade()
    {
        var match = Regex.Match(
            Css(),
            @"\.plf:has\(\.flow-list-page\) ::deep \.fmd\.fmd-detail-open > \.fmd-master\s*\{[^{}]*overflow-y:\s*auto;[^{}]*padding-bottom:\s*var\(--dock-fade-h\)",
            RegexOptions.Singleline);

        Assert.True(match.Success, "the scrolling tree column does not reserve the dock fade");
    }

    private static string Css()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return File.ReadAllText(Path.Combine(dir!, "src", "Web", "FlowOS.Web.UI", "Components", "Layout", "PlatformLayout.razor.css"));
    }
}
