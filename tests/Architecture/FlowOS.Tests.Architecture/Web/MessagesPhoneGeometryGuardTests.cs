// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #10102 («Повідомлення», boards InboxChats, NewChat, ChatTeacher, ChatTeam): on a phone the list's title stands 54 px over the search (the title's own line height of 1 — the pencil lives in the dock's
/// «Дії»), the picker's head carries 16 px of side and rises 5 px, the thread's glyph «‹» is 24 and its box reaches into the padding so the avatar stands at x = 38 and the name at x = 90 while the key stays a 44 px
/// target, and the composer's field stands at x = 58, 42 high. A page that gives these back its old numbers is how it came to differ from its boards.
/// </summary>
public sealed class MessagesPhoneGeometryGuardTests
{
    private static readonly string Pages = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Notifications");

    private static string Read(string file) => File.ReadAllText(Path.Combine(Pages, file));

    private const string Phone = @"@media \(max-width: 767\.98px\)\s*\{";

    [Fact]
    public void OnAPhone_TheListsTitleHasTheLineHeightOfOne()
    {
        var css = Read("MessagesPage.razor.css");

        Assert.Matches(@"\.ms-shell:not\(\.ms-shell--convo\) \.ms-title\s*\{\s*line-height:\s*1;", css);
    }

    [Fact]
    public void OnAPhone_ThePickersHeadCarriesTheBoardsSideAndRisesFivePx()
    {
        var css = Read("NewChatPicker.razor.css");

        Assert.Matches(Phone + @"[^@]*\.nc-head\s*\{\s*padding:\s*0 16px;\s*margin:\s*-5px 0 3px;", css);
        Assert.Matches(Phone + @"[^@]*\.nc-title\s*\{\s*line-height:\s*normal;", css);
    }

    [Theory]
    [InlineData("InboxConversation.razor.css", "ic", "ic-head .ic-avatar", "ic-field", "ic-tpl", "ic-send")]
    [InlineData("TeamChatPane.razor.css", "tc", "tc-head .tc-logo", "tc-field", "tc-tpl", "tc-send")]
    public void OnAPhone_TheThreadHeadAndComposerStandWhereTheBoardsDrawThem(string file, string p, string avatar, string field, string tpl, string send)
    {
        var css = Read(file);

        Assert.Matches(Phone + $@"[^@]*\.{p}-head\s*\{{\s*padding-block:\s*9px;", css);
        Assert.Matches(Phone + $@"[^@]*\.{p}-back\s*\{{\s*flex:\s*none;\s*margin:\s*-1px -12px -1px -16px;\s*font-size:\s*24px;", css);
        Assert.Matches(Phone + $@"[^@]*\.{Regex.Escape(avatar)}\s*\{{\s*width:\s*42px;\s*height:\s*42px;", css);
        Assert.Matches(Phone + $@"[^@]*\.{field}\s*\{{\s*padding:\s*9px 14px;", css);
        Assert.Matches(Phone + $@"[^@]*\.{tpl}\s*\{{\s*margin-left:\s*-4px;", css);
        Assert.Matches(Phone + $@"[^@]*\.{send}\s*\{{\s*margin-right:\s*-4px;", css);
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName;
        }

        throw new InvalidOperationException("Could not locate the repository root (FlowOS.sln).");
    }
}
