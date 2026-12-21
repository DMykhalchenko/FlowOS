// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #9400 (owner's phone, 2026-11-03) — a conversation on a phone is a FULL SCREEN (boards ChatTeacher / ChatTeam): the pane is <c>100dvh</c> and its stream must take what is left above the input row. The team chat's
/// stream kept its 62vh card cap on the phone while the personal chat's had it lifted, so the input row floated 190 px above the bottom with an empty band under it — measured on the personal chat, never on the team one.
/// The two panes are one screen drawn twice; this holds them to the same phone rule so the second is not forgotten again.
/// </summary>
public sealed class ConversationPanePhoneParityGuardTests
{
    [Theory]
    [InlineData("src/Web/FlowOS.Web.UI/Components/Pages/Notifications/InboxConversation.razor.css", "ic")]
    [InlineData("src/Web/FlowOS.Web.UI/Components/Pages/Notifications/TeamChatPane.razor.css", "tc")]
    public void ThePhonePane_IsTheWholeScreen_AndItsStreamIsNotCapped(string file, string prefix)
    {
        var css = File.ReadAllText(Path.Combine(FindRepoRoot(), file));
        var phone = string.Join('\n', Regex.Matches(css, @"@media \(max-width: 767\.98px\) \{(?<body>.*?)\n\}", RegexOptions.Singleline).Select(m => m.Groups["body"].Value));

        Assert.Matches($@"\.{prefix}-pane \{{[^}}]*height: 100dvh", phone);
        Assert.Matches($@"\.{prefix}-stream \{{[^}}]*max-height: none", phone);
    }

    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (current is not null && !File.Exists(Path.Combine(current, "FlowOS.sln")))
            current = Path.GetDirectoryName(current);

        return current ?? throw new InvalidOperationException("Repository root (FlowOS.sln) not found.");
    }
}
