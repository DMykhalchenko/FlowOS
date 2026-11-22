// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Seeding;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// FlowOS#11048, layer 6 (D10) — the demo stand holds the catalogue's states: a state is carried by a stand when every scenario of the state runs in that stand's seed profile (demo → `demo`, staging → `reference`), so the
// list of «what the demo stand holds» is read off the profile and cannot drift from it. The daily reset of the demo stand (flowos-ops#2902) takes the states whose list holds «demo».
public sealed class StandsCarryingTests
{
    // States with data that no stand boots in full, each with its reason. Anything else with data must be carried by a stand, or the catalogue holds a state nobody's boot can make.
    private static readonly string[] CarriedByNoStand =
    [
        "stand-mockups",       // its scenarios belong to the `mockups` profile only (the v3.1 mockup wave)
        "stand-verification",  // the verification stand: `demo` and `reference` each run part of it, neither all
    ];

    [Fact]
    public void AStateWhoseScenariosAllRunInTheDemoProfileIsCarriedByDemoOnly_WhenReferenceRunsOnlySome()
    {
        // host-first-day: both its scenarios run in `demo`, only one in `reference`. An «any» rule would say both stands.
        Assert.Equal(["demo"], StandCatalog.StandsCarrying(StandCatalog.Find("host-first-day")!));
    }

    [Fact]
    public void AStateOnlyTheReferenceProfileRuns_IsCarriedByStagingOnly()
    {
        Assert.Equal(["staging"], StandCatalog.StandsCarrying(StandCatalog.Find("host-reference-syntez")!));
    }

    [Fact]
    public void AStateBothProfilesRun_IsCarriedByBothStands_InAStableOrder()
    {
        Assert.Equal(["demo", "staging"], StandCatalog.StandsCarrying(StandCatalog.Find("host-clients")!));
    }

    [Fact]
    public void AStateWithNoScenarioYet_IsCarriedByNoStand()
    {
        var pending = new StandState("future", StandRole.Host, "a state whose data is not built", [], [], [], [], PendingLayer: 9);

        Assert.Empty(StandCatalog.StandsCarrying(pending));
    }

    [Fact]
    public void EveryStateWithData_IsCarriedByAStand_ExceptTheNamedOnes()
    {
        var uncarried = StandCatalog.All
            .Where(s => s.Scenarios.Count > 0 && StandCatalog.StandsCarrying(s).Count == 0)
            .Select(s => s.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        // Both directions: a new state no stand boots fails here by name, and a named one that a profile now runs in full says it can leave the list.
        Assert.Equal(CarriedByNoStand.Order(StringComparer.Ordinal).ToArray(), uncarried);
    }

    [Fact]
    public void TheDoorsListing_SaysWhichStandsCarryTheState()
    {
        var listing = StandStateListing.Of(StandCatalog.Find("host-clients")!);

        Assert.Equal(["demo", "staging"], listing.Stands);
    }
}
