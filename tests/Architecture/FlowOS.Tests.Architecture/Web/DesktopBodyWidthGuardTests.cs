// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

// D46-N6 (owner 2026-10-22): from 1024 px, with the rail on, the body of a page runs from the rail to the right edge with a 24 px gutter — no centring, no common max-width. The override of the shells that had a width of their own
// is ONE block in MainLayout.razor.css under `.flow-shell--rail` (so the flag-off layout keeps its old width and a page's own stylesheet is not edited). The browser measure (the box of `.me-shell`, `.cal-shell` at 1440 px is
// `window − 108 − 48` wide) is the verify probe `probe-page-width.js`; this guard keeps the block from being dropped and from losing a shell.
public sealed class DesktopBodyWidthGuardTests
{
    private static readonly string[] FreedShells = ["me-shell", "ven-shell", "sc-shell", "ins-shell", "cl-shell", "fsp-shell", "fh-shell", "mf-shell", "wn-shell", "mn-shell"];

    private static readonly string RepoRoot = FindRepoRoot();

    private static string Css(params string[] path) =>
        Regex.Replace(File.ReadAllText(Path.Combine([RepoRoot, .. path])), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

    [Fact]
    public void WithTheRailOn_FromTheDesktop_EveryFreedShellLosesItsMaxWidth()
    {
        var layout = Css("src", "Web", "FlowOS.Web.UI", "Components", "Layout", "MainLayout.razor.css");
        var media = layout[layout.IndexOf("@media (min-width: 1024px)", StringComparison.Ordinal)..];

        Assert.Contains(".flow-shell--rail", media);   // the positive half: the block IS under the rail's class
        foreach (var shell in FreedShells)
            Assert.Matches($@"\.flow-shell--rail\s+::deep\s+\.{shell}\b", layout);

        Assert.Matches(@"max-width:\s*none", media);
    }

    [Fact]
    public void TheFeedShellsOldColumn_StaysOnlyWhereThereIsNoRail()
    {
        var feed = Css("src", "Web", "FlowOS.Web", "Components", "Pages", "Student", "FeedPage.razor.css");

        // The 720 px centred column is declared under 768 px+ without any `.flow-shell--rail` ancestor, so the override above is the only thing that can take it away: its presence is asserted by the first test.
        Assert.Matches(@"@media \(min-width: 768px\)\s*\{\s*\.me-shell\s*\{\s*max-width:\s*720px;\s*margin-inline:\s*auto;", feed);
        Assert.DoesNotContain(".flow-shell--rail", feed);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
