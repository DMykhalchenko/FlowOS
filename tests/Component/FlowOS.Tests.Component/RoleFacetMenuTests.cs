using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// Top-bar role-facet label — display-only (page-canon §1; switching moved to settings §5a, #1836).
public sealed class RoleFacetMenuTests : FlowOSTestContext
{
    private static readonly IReadOnlyList<FacetOption> TwoFacets =
    [
        new(AppFacet.Student, "Учень"),
        new(AppFacet.Teacher, "Викладач"),
    ];

    [Fact]
    public void SingleFacet_ShowsLabel_NoSwitcher()
    {
        var cut = Render<RoleFacetMenu>(ps => ps
            .Add(p => p.Items, new List<FacetOption> { new(AppFacet.Student, "Учень") })
            .Add(p => p.Active, AppFacet.Student));

        Assert.Contains("Учень", cut.Markup);
        Assert.DoesNotContain("rfm-toggle", cut.Markup);
    }

    [Fact]
    public void MultipleFacets_ShowsCurrentLabel_DisplayOnly()
    {
        var cut = Render<RoleFacetMenu>(ps => ps
            .Add(p => p.Items, TwoFacets)
            .Add(p => p.Active, AppFacet.Student));

        Assert.Contains("Учень", cut.Markup);            // current facet shown
        Assert.DoesNotContain("rfm-toggle", cut.Markup); // display-only — no switcher
        Assert.DoesNotContain("rfm-menu", cut.Markup);   // no menu
        Assert.Empty(cut.FindAll("button"));             // nothing interactive
    }

    [Fact]
    public void ShowsTheActiveFacetLabel()
    {
        var cut = Render<RoleFacetMenu>(ps => ps
            .Add(p => p.Items, TwoFacets)
            .Add(p => p.Active, AppFacet.Teacher));

        Assert.Contains("Викладач", cut.Markup);         // active = Teacher → its label
    }
}
