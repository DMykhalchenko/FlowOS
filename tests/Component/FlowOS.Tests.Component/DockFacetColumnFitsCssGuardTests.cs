// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// Owner, 2026-11-06 (phone screenshot of /calendar): the «Джерело» row — three labels — ran off the left of the screen. The column keeps a 16px page margin and its option
// row wraps; the claim itself is measured live (no `.dka-col` descendant left of 8px at 360 and 390), this stops the two rules being dropped later.
public sealed class DockFacetColumnFitsCssGuardTests
{
    [Fact]
    public void TheColumnKeepsThePageMargin_AndTheOptionRowWraps()
    {
        var css = Strip(File.ReadAllText(Path.Combine(Root(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowDock.razor.css")));
        var dock = File.ReadAllText(Path.Combine(Root(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowDock.razor"));

        Assert.Contains("dka-opts", dock);
        Assert.Matches(@"\.dka-opts\s*\{[^}]*flex-wrap:\s*wrap;[^}]*justify-content:\s*flex-end;", css);
        Assert.Matches(@"\.dka-col\s*\{[^}]*max-width:\s*calc\(100%\s*-\s*16px", css);
    }

    // Owner, 2026-12-16 (phone, keyboard up): the facet column and the dock stood over the header. D52-K5c: while the search field is open one bar stands above the keyboard.
    [Fact]
    public void TheTypingState_HidesTheDockAndTheOtherRows_AndLeavesOneBarAboveTheKeyboard()
    {
        var css = Strip(File.ReadAllText(Path.Combine(Root(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowDock.razor.css")));

        Assert.Matches(@"\.dock-wrap\.dock--typing\s*>\s*\.dock\s*\{[^}]*display:\s*none", css);
        Assert.Matches(@"\.dka--typing\s+\.dka-row:not\(\.dka-row--search\)\s*\{[^}]*display:\s*none", css);
        Assert.Matches(@"\.dka--typing\s+\.dka-col\s*\{[^}]*left:\s*16px;[^}]*right:\s*16px;[^}]*max-width:\s*none", css);
        Assert.Matches(@"\.dka--typing\s+\.dka-field\s*\{[^}]*height:\s*48px", css);
    }

    private static string Strip(string css) => Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

    private static string Root()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return dir!;
    }
}
