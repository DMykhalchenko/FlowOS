// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #9232 — LandingLayout un-locks the document (the public pages flow), so a FlowSheet or any other modal layer over
// `/p/{slug}` let the page behind scroll. The lock must follow every modal layer that sits over a flowing page.
public sealed class ModalLayerDocumentScrollLockCssGuardTests
{
    [Theory]
    [InlineData(".fsh-scrim")]
    [InlineData(".lp-menu[data-open=\"true\"]")]
    [InlineData(".vlb-sheet-page")]
    [InlineData(".bk-over-page")]
    public void DocumentScroll_IsLocked_WhileTheLayerIsUp(string layer)
    {
        var css = Read();
        var selector = $@"html:has\(body {Regex.Escape(layer)}\),\s*body:has\({Regex.Escape(layer)}\)";
        Assert.Matches(new Regex(selector + @"[^{]*\{[^}]*overflow:\s*hidden"), css);
    }

    [Fact]
    public void BookingSheet_LocksTheDocumentBelow64rem_AndLeavesThePageLiveFromIt()
    {
        var css = Read();
        Assert.Matches(new Regex(@"@media\s*\(max-width:\s*63\.99rem\)\s*\{\s*html:has\(body \.bk-sheet-page\),\s*body:has\(\.bk-sheet-page\)\s*\{[^}]*overflow:\s*hidden"), css);
        Assert.Single(Regex.Matches(css, Regex.Escape("body:has(.bk-sheet-page)")));
    }

    [Fact]
    public void TheLock_FollowsTheLandingUnlock_SoItWinsTheTie()
    {
        var css = Read();
        var unlock = css.IndexOf("body:has(.lp-root) {", StringComparison.Ordinal);
        var lockAt = css.IndexOf("body:has(.fsh-scrim)", StringComparison.Ordinal);
        Assert.True(unlock >= 0 && lockAt > unlock);
    }

    // #11264 — the reading frame (/help, a public article) lifts the lock the way the landing does, and a modal layer over it still wins the tie.
    [Fact]
    public void TheReadingFrame_LiftsTheDocumentLock_BeforeTheSheetRules()
    {
        var css = Read();
        Assert.Matches(new Regex(@"html:has\(body \.rd-root\),\s*body:has\(\.rd-root\)\s*\{[^}]*height:\s*auto;[^}]*overflow:\s*auto"), css);
        Assert.Matches(new Regex(@"body:has\(\.rd-root\)\s*\{\s*overflow:\s*visible"), css);
        var unlock = css.IndexOf("body:has(.rd-root) {", StringComparison.Ordinal);
        Assert.True(unlock >= 0 && css.IndexOf("body:has(.fsh-scrim)", StringComparison.Ordinal) > unlock);
        Assert.True(css.IndexOf("body:has(.shs-layer[data-open=\"true\"])", StringComparison.Ordinal) > unlock);
    }

    private static string Read()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        var text = File.ReadAllText(Path.Combine(dir!, "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "app.css"));
        return Regex.Replace(text, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
