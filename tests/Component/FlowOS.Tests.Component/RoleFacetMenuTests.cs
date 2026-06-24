using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// F3a — top-bar role-facet switcher (page-canon §1).
public sealed class RoleFacetMenuTests : FlowOSTestContext
{
    private static readonly IReadOnlyList<FacetOption> TwoFacets =
    [
        new(AppFacet.Student, "Учень"),
        new(AppFacet.Teacher, "Викладач"),
    ];

    [Fact]
    public void SingleFacet_RendersNothing()
    {
        var cut = Render<RoleFacetMenu>(ps => ps
            .Add(p => p.Items, new List<FacetOption> { new(AppFacet.Student, "Учень") })
            .Add(p => p.Active, AppFacet.Student));

        Assert.DoesNotContain("rfm-toggle", cut.Markup);
    }

    [Fact]
    public void MultipleFacets_ShowsCurrent_AndOpensMenu()
    {
        var cut = Render<RoleFacetMenu>(ps => ps
            .Add(p => p.Items, TwoFacets)
            .Add(p => p.Active, AppFacet.Student));

        Assert.Contains("rfm-toggle", cut.Markup);
        Assert.Contains("Учень", cut.Markup);            // current facet shown
        Assert.DoesNotContain("rfm-menu", cut.Markup);   // closed initially

        cut.Find(".rfm-toggle").Click();

        Assert.Contains("rfm-menu", cut.Markup);
        Assert.Contains("Викладач", cut.Markup);         // the other facet appears
    }

    [Fact]
    public void SelectingFacet_RaisesOnSelect()
    {
        AppFacet? picked = null;
        var cut = Render<RoleFacetMenu>(ps => ps
            .Add(p => p.Items, TwoFacets)
            .Add(p => p.Active, AppFacet.Student)
            .Add(p => p.OnSelect, EventCallback.Factory.Create<AppFacet>(this, f => picked = f)));

        cut.Find(".rfm-toggle").Click();
        cut.FindAll(".rfm-item")[1].Click();   // Викладач

        Assert.Equal(AppFacet.Teacher, picked);
    }
}
