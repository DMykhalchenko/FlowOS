using FlowOS.Web.Components;

namespace FlowOS.Tests.Component;

// #6318 — the workspace is the one home for every facet. Enumerated from the enum rather than listed,
// so a facet added later is held to the same rule instead of silently falling outside the test.
public sealed class FacetRoutesTests
{
    public static TheoryData<AppFacet> AllFacets => new(Enum.GetValues<AppFacet>());

    [Theory]
    [MemberData(nameof(AllFacets))]
    public void Home_IsTheWorkspace_ForEveryFacet(AppFacet facet)
        => Assert.Equal("/me/workspace", FacetRoutes.Home(facet));
}
