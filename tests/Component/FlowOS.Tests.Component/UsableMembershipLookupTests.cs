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
}
