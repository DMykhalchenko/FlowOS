using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// F3c — the master-detail layout primitive (page-canon §2). Layout is CSS-driven; these assert the
// structural contract the CSS hooks onto.
public sealed class FlowMasterDetailTests : FlowOSTestContext
{
    [Fact]
    public void RendersBothSlots()
    {
        var cut = Render<FlowMasterDetail>(ps => ps
            .Add(p => p.Master, (RenderFragment)(b => b.AddMarkupContent(0, "<div class=\"m\">master</div>")))
            .Add(p => p.Detail, (RenderFragment)(b => b.AddMarkupContent(0, "<div class=\"d\">detail</div>"))));

        Assert.Contains("fmd-master", cut.Markup);
        Assert.Contains("fmd-detail", cut.Markup);
        Assert.Contains("master", cut.Markup);
        Assert.Contains("detail", cut.Markup);
    }

    [Fact]
    public void DetailOpen_AddsSwapClass()
    {
        var cut = Render<FlowMasterDetail>(ps => ps
            .Add(p => p.Master, (RenderFragment)(b => b.AddMarkupContent(0, "<span>m</span>")))
            .Add(p => p.Detail, (RenderFragment)(b => b.AddMarkupContent(0, "<span>d</span>")))
            .Add(p => p.DetailOpen, true));

        Assert.Contains("fmd-detail-open", cut.Markup);
    }

    [Fact]
    public void NoDetail_RendersMasterOnly()
    {
        var cut = Render<FlowMasterDetail>(ps => ps
            .Add(p => p.Master, (RenderFragment)(b => b.AddMarkupContent(0, "<span>m</span>"))));

        Assert.Contains("fmd-master", cut.Markup);
        Assert.DoesNotContain("fmd-detail\"", cut.Markup);
    }
}
