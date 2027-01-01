// SPDX-License-Identifier: Apache-2.0
using Xunit;

namespace FlowOS.Tests.Component;

// #13724 — the wide row's 130px column of seats left a phone 28px for the class name, and 0px in a started class. bUnit sees no CSS,
// so the stylesheet is read: the wide columns exist only from 560px of the panel, and below it the seats' column and the hall's line are hidden.
public sealed class PublicClassRowWideCssGuardTests
{
    [Fact]
    public void WideColumns_AreDrawnOnlyInAWidePanel()
    {
        var css = Read();
        var wide = css.IndexOf("@container class-rows (min-width: 560px)", StringComparison.Ordinal);

        Assert.True(wide > 0);
        Assert.DoesNotContain(".pcr--wide", css[..wide]);
        Assert.Contains("grid-template-columns: 72px minmax(0, 1fr) 130px auto", css[wide..]);
        Assert.Matches(@"\.pcr-who--desk,\s*\.pcr-seats\s*\{\s*display:\s*none", css[..wide]);
        Assert.Matches(@"\.pcr-who--phone,\s*\.pcr-trial--phone\s*\{\s*display:\s*none", css[wide..]);
    }

    private static string Read()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir!.FullName, "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "PublicClassRow.razor.css"));
    }
}
