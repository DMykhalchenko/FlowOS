// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using NSubstitute;

namespace FlowOS.Tests.Component;

public sealed class UsableMembershipLookupTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly MembershipClientId Client = MembershipClientId.New();
    private static readonly Guid SlotId = Guid.NewGuid();

    private static UsableMembershipLookup Build(ISlotFormatLookup format, params Membership[] held)
    {
        var repository = Substitute.For<IMembershipRepository>();
        repository
            .GetByClientAsync(Tenant, Client, Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(held);
        return new UsableMembershipLookup(
            new GetUsableMembershipQueryHandler(new GetUsableMembershipsQueryHandler(repository)),
            new StudioTime(new ConfigurationBuilder().Build()),
            format);
    }

    private static Membership Held(bool coversIndividual) => Membership.Create(
        Tenant, Client, "Monthly", visits: 8,
        DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddMonths(1),
        scope: coversIndividual ? PlanScope.Group | PlanScope.Individual : PlanScope.Group);

    [Fact]
    public async Task HoldsNonCovering_IsTrue_ForAnIndividualSession_WhenOnlyAGroupMembershipIsHeld()
    {
        var lookup = Build(FixedSlotFormat.Individual, Held(coversIndividual: false));

        Assert.True(await lookup.HoldsNonCoveringMembershipAsync(Tenant, Client.Value, SlotId, CancellationToken.None));
    }

    [Fact]
    public async Task HoldsNonCovering_IsFalse_WhenACoveringMembershipIsAlsoHeld()
    {
        var lookup = Build(FixedSlotFormat.Individual, Held(coversIndividual: false), Held(coversIndividual: true));

        Assert.False(await lookup.HoldsNonCoveringMembershipAsync(Tenant, Client.Value, SlotId, CancellationToken.None));
    }

    [Fact]
    public async Task HoldsNonCovering_IsFalse_ForAGroupClass()
    {
        var lookup = Build(FixedSlotFormat.Group, Held(coversIndividual: false));

        Assert.False(await lookup.HoldsNonCoveringMembershipAsync(Tenant, Client.Value, SlotId, CancellationToken.None));
    }

    [Fact]
    public async Task HoldsNonCovering_IsFalse_WhenNoMembershipIsHeld()
    {
        var lookup = Build(FixedSlotFormat.Individual);

        Assert.False(await lookup.HoldsNonCoveringMembershipAsync(Tenant, Client.Value, SlotId, CancellationToken.None));
    }

    // #10467 (D19-M3): the muted line names the narrowest area of the class, in the owner's order.
    [Theory]
    [InlineData(PlanScope.Individual, PlanScope.Individual)]
    [InlineData(PlanScope.EventsAndWorkshops, PlanScope.EventsAndWorkshops)]
    [InlineData(PlanScope.Online | PlanScope.Group, PlanScope.Online)]
    [InlineData(PlanScope.Group, PlanScope.Group)]
    [InlineData(PlanScope.Individual | PlanScope.Online | PlanScope.EventsAndWorkshops, PlanScope.Individual)]
    [InlineData(PlanScope.EventsAndWorkshops | PlanScope.Online, PlanScope.EventsAndWorkshops)]
    [InlineData(PlanScope.Offsite, PlanScope.None)]
    public void PrimaryArea_PicksTheNarrowestAreaFirst(PlanScope classAreas, PlanScope expected) =>
        Assert.Equal(expected, PlanScopePhrase.PrimaryArea(classAreas));

    [Fact]
    public async Task NonCoveringArea_NamesTheAreaOfTheClass_WhenOnlyAGroupMembershipIsHeld()
    {
        var lookup = Build(FixedSlotFormat.Individual, Held(coversIndividual: false));

        Assert.Equal(PlanScope.Individual, await lookup.NonCoveringAreaAsync(Tenant, Client.Value, SlotId, CancellationToken.None));
    }

    [Fact]
    public async Task NonCoveringArea_IsNone_WhenAMembershipCoversTheClass_OrNoneIsHeld()
    {
        Assert.Equal(PlanScope.None, await Build(FixedSlotFormat.Group, Held(coversIndividual: false)).NonCoveringAreaAsync(Tenant, Client.Value, SlotId, CancellationToken.None));
        Assert.Equal(PlanScope.None, await Build(FixedSlotFormat.Individual).NonCoveringAreaAsync(Tenant, Client.Value, SlotId, CancellationToken.None));
    }

    [Theory]
    [InlineData(PlanScope.Individual, "Booking.Way.MembershipNotCovering.Individual")]
    [InlineData(PlanScope.EventsAndWorkshops, "Booking.Way.MembershipNotCovering.Events")]
    [InlineData(PlanScope.Online, "Booking.Way.MembershipNotCovering.Online")]
    [InlineData(PlanScope.Group, "Booking.Way.MembershipNotCovering.Group")]
    [InlineData(PlanScope.None, "Booking.Way.MembershipNotCovering")]
    public void ResourceKey_IsPerArea_AndGenericWhenThereIsNone(PlanScope area, string key) =>
        Assert.Equal(key, PlanScopePhrase.ResourceKey(area));
}
