// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13060, board DeskMyMembershipsEmpty: from 1366 px the three «Мої …» lists keep a place for the detail panel, but an empty list opens none, so it takes the full width.
// The width itself is measured live; this stops the override being dropped, or losing to the narrower rule by being written before it.
public sealed class EmptyMyListsWidthCssGuardTests
{
    [Theory]
    [InlineData("Pages/Student/MyMembershipsPage", "mm", ".mm-empty", "class=\"mm-empty\"")]
    [InlineData("Shared/MyPaymentsBody", "mp", ".mp-empty", "class=\"mp-empty\"")]
    [InlineData("Shared/MySeekRequestsBody", "msr", "[data-state=\"empty\"]", "data-state=\"empty\"")]
    public void AnEmptyList_HoldsNoPlaceForThePanel(string component, string root, string emptyState, string markup)
    {
        var page = Path.Combine(Root(), "src", "Web", "FlowOS.Web", "Components", component);
        var css = Regex.Replace(File.ReadAllText(WebSources.Resolve(page + ".razor.css")), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        var held = Regex.Match(css, $@"\.flow-shell--rail \.{root} \{{ max-width: calc");
        var released = Regex.Match(css, $@"@media \(min-width: 1366px\) \{{ \.flow-shell--rail \.{root}:has\({Regex.Escape(emptyState)}\) \{{ max-width: none; \}} \}}");

        Assert.True(held.Success);
        Assert.True(released.Success && released.Index > held.Index);
        Assert.Contains(markup, File.ReadAllText(WebSources.Resolve(page + ".razor")));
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
