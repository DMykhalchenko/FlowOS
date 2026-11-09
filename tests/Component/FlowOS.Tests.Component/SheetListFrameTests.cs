// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Component;

// D52-H2: the head (title, search) and the list are two slots, so the head can be pinned and only the list scroll.
public sealed class SheetListFrameTests : FlowOSTestContext
{
    [Fact]
    public void TheHeadAndTheListAreTwoSlots_TheHeadFirst()
    {
        var cut = Render<SheetListFrame>(p => p
            .Add(c => c.Head, (RenderFragment)(b => b.AddMarkupContent(0, "<h2 id=\"t\">Title</h2><input id=\"q\" type=\"search\" />")))
            .Add(c => c.ChildContent, (RenderFragment)(b => b.AddMarkupContent(0, "<ul id=\"l\"><li>one</li></ul>"))));

        var head = cut.Find(".slf-head");
        Assert.NotNull(head.QuerySelector("#t"));
        Assert.NotNull(head.QuerySelector("#q"));
        Assert.Null(head.QuerySelector("#l"));
        Assert.NotNull(cut.Find(".slf-list #l"));
        Assert.True(cut.Markup.IndexOf("slf-head", StringComparison.Ordinal) < cut.Markup.IndexOf("slf-list", StringComparison.Ordinal));
    }
}
