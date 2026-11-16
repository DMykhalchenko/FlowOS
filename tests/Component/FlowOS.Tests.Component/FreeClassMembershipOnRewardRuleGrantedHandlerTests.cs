// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Memberships;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #7400 / DEC-248 item 6 — a studio's free-class reward is a membership of that many visits for the client, once per grant.
public sealed class FreeClassMembershipOnRewardRuleGrantedHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 10, 0, 0, TimeSpan.Zero);
    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _client = Guid.NewGuid();
    private readonly Guid _grant = Guid.NewGuid();
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();

    private FreeClassMembershipOnRewardRuleGrantedHandler Handler() =>
        new(new CreateFreeClassMembershipFromRewardHandler(_memberships), new FixedClock(Now));

    private OutboxMessage Message(int visits = 1) => OutboxMessage.For(
        _tenant,
        "FlowOS.Modules.Gamification.Domain.Events.RuleFreeClassGranted",
        JsonSerializer.Serialize(new
        {
            TenantId = new { Value = _tenant.Value },
            GrantId = new { Value = _grant },
            Subject = new { Kind = 0, Id = _client },
            Visits = visits,
        }),
        Now);

    [Fact]
    public async Task AGrantMakesOneMembershipOfItsVisits_CoveringIndividualSessions_ForNinetyDays()
    {
        _memberships.GetByClientAsync(_tenant, new MembershipClientId(_client), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([]);

        await Handler().HandleAsync(Message(visits: 2), CancellationToken.None);

        await _memberships.Received(1).AddAsync(
            Arg.Is<Membership>(m => m.RemainingVisits == 2 && m.SourceBookingId == _grant && m.TenantId == _tenant
                && m.ClientId == new MembershipClientId(_client) && m.CoversIndividualSessions
                && m.PlanName == CreateFreeClassMembershipFromRewardHandler.PlanName
                && m.ValidUntil > Now.AddDays(80) && m.ValidUntil < Now.AddDays(100)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARedeliveryOfTheSameGrant_MakesNoSecondMembership()
    {
        var first = Membership.Create(_tenant, new MembershipClientId(_client), "x", 1, Now, Now.AddDays(90), sourceBookingId: _grant);
        _memberships.GetByClientAsync(_tenant, new MembershipClientId(_client), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([first]);

        await Handler().HandleAsync(Message(), CancellationToken.None);

        await _memberships.DidNotReceive().AddAsync(Arg.Any<Membership>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnUnreadablePayload_Throws_SoTheOutboxRetriesIt()
    {
        var bad = OutboxMessage.For(_tenant, "FlowOS.Modules.Gamification.Domain.Events.RuleFreeClassGranted", "{}", Now);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(bad, CancellationToken.None));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
