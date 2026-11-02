using System.Text.RegularExpressions;

namespace FlowOS.Tests.Component;

/// <summary>
/// #9340, DEC-189 C3 — at most one floating element in the lower zone above the dock, and on a phone that one is the filter FAB. The bottom
/// banners (passkey offer, install offer, cookie notice) run the full width and sit under the FAB (z-index 38–40 against 40), so while a FAB is on the page
/// they take the room to its left, and while the fan is open they are not drawn. The rules live in app.css because the banners' own CSS is scoped.
/// </summary>
public sealed class FloatingBannerBesideFabCssGuardTests
{
    [Fact]
    public void BannersTakeTheRoomLeftOfTheFab_AndStepAsideWhileTheFanIsOpen_OnAPhone()
    {
        var app = Strip(File.ReadAllText(System.IO.Path.Combine(Root(), "src", "Web", "FlowOS.Web", "wwwroot", "css", "app.css")));

        Assert.Matches(new Regex(@"@media\s*\(max-width:\s*767\.98px\)\s*\{\s*body:has\(\.ff-fab\)\s*:is\(\.pp,\s*\.ip,\s*\.cc\)\s*\{\s*right:\s*calc\(16px\s*\+\s*var\(--fab-size\)\s*\+\s*12px\);\s*margin-inline:\s*0;\s*\}\s*body:has\(\.ff-fan\)\s*:is\(\.pp,\s*\.ip,\s*\.cc\)\s*\{\s*display:\s*none;"), app);

        // The control: the FAB's own offset is the 16px the banner rule counts from, so the two cannot drift apart unnoticed.
        var fab = Strip(File.ReadAllText(System.IO.Path.Combine(Root(), "src", "Web", "FlowOS.Web", "Components", "Shared", "FlowFilter.razor.css")));
        Assert.Matches(new Regex(@"\.ff-fab,\s*\.ff-fan\s*\{\s*position:\s*fixed;\s*right:\s*16px;"), fab);
    }

    private static string Strip(string css) => Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

    private static string Root()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(System.IO.Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        return dir!;
    }
}
