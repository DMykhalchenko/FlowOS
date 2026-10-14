using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-331 / D40-K1 — GTM cannot be unloaded, so leaving (or entering) a marketing route inside the
// circuit must become a full document load; moving inside one side must not.
public sealed class AnalyticsBoundaryTests : FlowOSTestContext
{
    private Bunit.TestDoubles.BunitNavigationManager Start(string path)
    {
        var nav = (Bunit.TestDoubles.BunitNavigationManager)Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(path);
        Render<AnalyticsBoundary>();
        return nav;
    }

    [Theory]
    [InlineData("/", "/calendar")]
    [InlineData("/pricing", "/me/feed")]
    [InlineData("/privacy", "/account/sign-in")]
    [InlineData("/calendar", "/pricing")]
    [InlineData("/me/feed", "/")]
    public void CrossingTheBoundary_ForcesAFullLoad(string from, string to)
    {
        var nav = Start(from);

        nav.NavigateTo(to);

        Assert.True(nav.History.First().Options.ForceLoad);
        Assert.EndsWith(to, nav.History.First().Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/", "/pricing")]
    [InlineData("/me/feed", "/calendar")]
    [InlineData("/s/studio", "/s/studio/book/3f2c1b9e-0000-0000-0000-000000000000")]
    public void MovingWithinOneSide_StaysInTheCircuit(string from, string to)
    {
        var nav = Start(from);

        nav.NavigateTo(to);

        Assert.False(nav.History.First().Options.ForceLoad);
    }
}
