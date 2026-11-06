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
        var css = Strip(File.ReadAllText(Path.Combine(Root(), "src", "Web", "FlowOS.Web", "Components", "Shared", "FlowDock.razor.css")));
        var dock = File.ReadAllText(Path.Combine(Root(), "src", "Web", "FlowOS.Web", "Components", "Shared", "FlowDock.razor"));

        Assert.Contains("dka-opts", dock);
        Assert.Matches(@"\.dka-opts\s*\{[^}]*flex-wrap:\s*wrap;[^}]*justify-content:\s*flex-end;", css);
        Assert.Matches(@"\.dka-col\s*\{[^}]*max-width:\s*calc\(100%\s*-\s*16px", css);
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
