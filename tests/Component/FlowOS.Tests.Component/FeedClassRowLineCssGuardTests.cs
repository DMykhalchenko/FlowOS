// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// Owner, 2026-10-21: a feed item showed two lines under it. `.cr` (the class row) draws its own full-width line, as the boards do, and the feed's inset hairline
// `.fd-item::after` was still drawn under it — measured live, two lines per item wherever a class row renders and one under a FlowCard. This is a stylesheet guard for the
// same reason FeedDayDividerDepthCssGuardTests is one: the visual claim is measured live (lines per item), and a source guard stops the rule being dropped later.
public sealed class FeedClassRowLineCssGuardTests
{
    [Fact]
    public void AnItemThatHoldsAClassRow_DrawsNoHairlineOfItsOwn_TheRowHasItsLine()
    {
        var feed = ReadCss("src", "Web", "FlowOS.Web", "Components", "Pages", "Student", "FeedPage.razor.css");
        var row = ReadCss("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowClassRow.razor.css");

        // The positive halves, in the same test (verify gate 3): the feed's hairline and the row's own line must both be found by the same kind of pattern,
        // or "the second line is gone" is passing because the instrument found nothing.
        Assert.Contains(".fd-item::after", feed);
        Assert.Matches(@"\.cr\s*\{[^}]*border-bottom:\s*1px solid", row);
        Assert.Matches(@"\.fd-item:has\(>\s*\.cr\)::after\s*\{\s*content:\s*none;", feed);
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
