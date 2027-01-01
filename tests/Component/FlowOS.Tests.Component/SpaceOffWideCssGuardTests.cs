// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Component;

// #14004, board DeskSpaceOff: on a wide screen a switched-off space is told in a column, not across the window. A component test cannot lay a page out; the measured half is a probe at 1440.
public partial class SpaceOffWideCssGuardTests
{
    [Fact]
    public void OnAWideScreen_TheViewIsAColumn_AndTheKeysFollowTheRows()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        var css = File.ReadAllText(WebSources.Resolve(Path.Combine(dir!.FullName, "src", "Web", "FlowOS.Web", "Components", "Pages", "Public", "SpaceOffView.razor.css")));

        var wide = WideBlock().Match(css).Groups[1].Value;

        Assert.Matches(@"\.sh-off\s*\{[^}]*width:\s*480px;[^}]*margin:\s*0 auto", wide);
        Assert.Matches(@"\.sh-off-keys\s*\{[^}]*margin-top:\s*16px", wide);
    }

    [GeneratedRegex(@"@media \(min-width: 1024px\)\s*\{(.*)\}", RegexOptions.Singleline)]
    private static partial Regex WideBlock();
}
