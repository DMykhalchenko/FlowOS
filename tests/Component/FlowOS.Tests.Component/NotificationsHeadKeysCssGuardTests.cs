// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13037 — the label of a head key hangs below the key, outside its height (D52-K10b): a head over a scrolling list keeps the room for it, or the word lies on the list's scrollbar.
// The overlap itself is measured live; this stops the room being dropped.
public sealed class NotificationsHeadKeysCssGuardTests
{
    [Fact]
    public void TheHead_KeepsTheRoomForTheKeysLabel_FromTheDesktopWidth()
    {
        var css = Regex.Replace(File.ReadAllText(Path.Combine(Root(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Notifications", "NotificationsPage.razor.css")), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        Assert.Matches(@"@media\s*\(min-width:\s*1024px\)\s*\{\s*\.mn-header:has\(\.fha\)\s*\{\s*padding-bottom:\s*20px;", css);
    }

    private static string Root()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return dir!;
    }
}
