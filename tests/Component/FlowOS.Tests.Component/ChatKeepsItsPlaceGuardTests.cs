// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Component;

// #13898: «Раніше» must not move what the person is reading. The browser holds the topmost element it sees, and bUnit has no layout, so the two things it needs are held here:
// the key and the days are never that element, and a message keeps its own element when a page is put above it. Either one alone lets the stream jump (measured in Chrome).
public sealed class ChatKeepsItsPlaceGuardTests
{
    [Theory]
    [InlineData("InboxConversation", "ic")]
    [InlineData("TeamChatPane", "tc")]
    public void TheKeyAndTheDaysAreNotTheAnchor_AndEveryMessageKeepsItsElement(string component, string prefix)
    {
        var path = Path.Combine(Web(), "Components", "Pages", "Notifications", component + ".razor");
        var css = File.ReadAllText(WebSources.Resolve(path + ".css"));
        var razor = File.ReadAllText(WebSources.Resolve(path));

        Assert.Matches($@"\.{prefix}-older \{{[^}}]*overflow-anchor: none;", css);
        Assert.Matches($@"\.{prefix}-day \{{[^}}]*overflow-anchor: none;", css);
        Assert.Matches(new Regex($@"<div @key=""m\.Id"" class=""{prefix}-msg "), razor);
        Assert.Matches(new Regex($@"<div class=""{prefix}-day"" @key=""day\.Date"">"), razor);
    }

    private static string Web()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly."), "src", "Web", "FlowOS.Web");
    }
}
