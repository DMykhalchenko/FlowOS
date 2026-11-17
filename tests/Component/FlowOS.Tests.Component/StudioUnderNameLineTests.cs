using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// D19-S3, #10444 — the line under the name of a space: the rows the host chose, in their order, in the words of the «Умови» sheet. Each negative carries
// its control in the same test: «no line» must fail for a composer that drew nothing at all.
public sealed class StudioUnderNameLineTests : FlowOSTestContext
{
    private static StudioPublicHome Home(string[]? keys, StudioPublicNearby[]? nearby = null) =>
        new("Demo Studio", "demo", null, null, null, null, [], [], [],
            Conditions: new StudioPublicConditions(
            [
                new StudioPublicConditionGroup("safety", "Light and safety",
                [
                    new StudioPublicConditionItem("power.generator", "Generator", IsOwn: false, Hours: 6),
                    new StudioPublicConditionItem("safety.shelter", "Shelter", IsOwn: false, ShelterMinutes: 2),
                    new StudioPublicConditionItem("safety.aid", "First aid", IsOwn: false),
                ], []),
                new StudioPublicConditionGroup("own", "", [new StudioPublicConditionItem("Cat", "Cat", IsOwn: true)], []),
            ]),
            Nearby: nearby, UnderNameKeys: keys);

    private string? Line(StudioPublicHome home) =>
        StudioUnderNameLine.Compose(home, Services.GetRequiredService<IStringLocalizer<StudioConditionsResource>>());

    [Fact]
    public void NothingChosen_IsNoLine()
    {
        Assert.Null(Line(Home(null)));
        Assert.Null(Line(Home([])));
        Assert.NotNull(Line(Home(["safety.aid"])));
    }

    [Fact]
    public void TheRowsAreJoined_InTheOrderTheHostChose_EachWithItsValue()
    {
        Assert.Equal("Shelter 2 min · Generator up to 6 h", Line(Home(["safety.shelter", "power.generator"])));
        Assert.Equal("Generator up to 6 h · Shelter 2 min", Line(Home(["power.generator", "safety.shelter"])));
    }

    [Fact]
    public void ARowWithNoValue_IsItsName()
    {
        Assert.Equal("First aid", Line(Home(["safety.aid"])));
    }

    [Fact]
    public void ANearbyRow_ReadsAsItsKindAndMetres()
    {
        Assert.Equal("Generator up to 6 h · Metro 150 m", Line(Home(["power.generator", "nearby.Metro"], [new("Metro", 150)])));
    }

    [Fact]
    public void AKeyThePageNoLongerCarries_IsSkipped_NotDrawnAsAKey()
    {
        Assert.Equal("First aid", Line(Home(["gone.key", "safety.aid", "nearby.Metro"])));
        Assert.Null(Line(Home(["gone.key"])));
    }

    [Fact]
    public void AnOwnAmenity_IsNeverTheLine()
    {
        Assert.Null(Line(Home(["Cat"])));
    }
}
