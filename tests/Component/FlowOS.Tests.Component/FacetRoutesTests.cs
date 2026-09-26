using FlowOS.Web.Components;

namespace FlowOS.Tests.Component;

// #6368 — «Актуальне» is the one home for every facet (it was /me/workspace under #6318, a page #6368 retired). Enumerated from the enum rather than listed,
// so a facet added later is held to the same rule instead of silently falling outside the test.
public sealed class FacetRoutesTests
{
    public static TheoryData<AppFacet> AllFacets => new(Enum.GetValues<AppFacet>());

    [Theory]
    [MemberData(nameof(AllFacets))]
    public void Home_IsTheFeed_ForEveryFacet(AppFacet facet)
        => Assert.Equal("/me/feed", FacetRoutes.Home(facet));
}
