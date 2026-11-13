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

// DEC-405 / #10302 — a membership for one class is made for a cancelled class's student exactly when they chose it.
public sealed class OneClassMembershipOnBookingCancellationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 13, 10, 0, 0, TimeSpan.Zero);
    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _client = Guid.NewGuid();
    private readonly Guid _booking = Guid.NewGuid();
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();

    private OneClassMembershipOnBookingCancellationHandler Handler() =>
        new(new CreateOneClassMembershipForCancelledClassHandler(_memberships), new FixedClock(Now));

    private OutboxMessage Message(int? outcome) => OutboxMessage.For(
        _tenant,
        "FlowOS.Modules.Booking.Domain.Events.BookingCancelled",
        JsonSerializer.Serialize(new
        {
            TenantId = new { Value = _tenant.Value },
            BookingId = new { Value = _booking },
            ClientId = new { Value = _client },
            ClassCancelOutcome = outcome,
        }),
        Now);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task AMembershipOrMoveOutcome_MakesAOneVisitMembershipForTheStudent(int outcome)
    {
        _memberships.GetByClientAsync(_tenant, new MembershipClientId(_client), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([]);

        await Handler().HandleAsync(Message(outcome), CancellationToken.None);

        await _memberships.Received(1).AddAsync(
            Arg.Is<Membership>(m => m.RemainingVisits == 1 && m.SourceBookingId == _booking && m.ClientId == new MembershipClientId(_client)
                && m.PlanName == CreateOneClassMembershipForCancelledClassHandler.PlanName),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(null)]
    public async Task ARefundOrNoChoice_MakesNothing(int? outcome)
    {
        await Handler().HandleAsync(Message(outcome), CancellationToken.None);

        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task ARedelivery_FindsTheMembershipItAlreadyMade_AndMakesNoSecondOne()
    {
        var made = Membership.Create(_tenant, new MembershipClientId(_client), "x", 1, Now, Now.AddDays(90), sourceBookingId: _booking);
        _memberships.GetByClientAsync(_tenant, new MembershipClientId(_client), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([made]);

        await Handler().HandleAsync(Message(1), CancellationToken.None);

        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
