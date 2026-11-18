// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-420 (#10849) — a late cancellation by the participant takes one visit from the membership the booking was paid from,
// once per booking, and never turns an exhausted, expired, paused or unlimited membership into a failure.
public sealed class ConsumeLateCancelVisitTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 18, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 18);
    private readonly TenantId _tenant = TenantId.New();
    private readonly IMembershipRepository _repository = Substitute.For<IMembershipRepository>();

    private ConsumeLateCancelVisitHandler Handler() => new(_repository, new FixedClock(Now));

    private Membership Held(int visits = 3, bool unlimited = false, int validDays = 30)
    {
        var m = Membership.Create(_tenant, MembershipClientId.New(), "Базовий", visits, Now.AddDays(-1), Now.AddDays(validDays), isUnlimited: unlimited);
        _repository.FindAsync(m.Id, _tenant, Arg.Any<CancellationToken>()).Returns(m);
        return m;
    }

    private Task<bool> Run(Membership m, Guid booking) =>
        Handler().HandleAsync(new ConsumeLateCancelVisitCommand(_tenant, m.Id, booking, Today), CancellationToken.None);

    [Fact]
    public async Task TakesOneVisitAndSaves()
    {
        var m = Held();

        Assert.True(await Run(m, Guid.NewGuid()));

        Assert.Equal(2, m.RemainingVisits);
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARedeliveryForTheSameBooking_TakesNothingMore()
    {
        var m = Held();
        var booking = Guid.NewGuid();

        Assert.True(await Run(m, booking));
        Assert.False(await Run(m, booking));

        Assert.Equal(2, m.RemainingVisits);
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnUnlimitedMembership_HasNothingToTake()
    {
        var m = Held(unlimited: true);

        Assert.False(await Run(m, Guid.NewGuid()));

        Assert.Empty(m.ConsumedVisits);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ASpentMembership_IsNotAFailure()
    {
        var m = Held(visits: 1);
        m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now);

        Assert.False(await Run(m, Guid.NewGuid()));
    }

    [Fact]
    public async Task APausedMembership_IsNotAFailure()
    {
        var m = Held();
        m.Suspend("holiday");

        Assert.False(await Run(m, Guid.NewGuid()));
        Assert.Equal(3, m.RemainingVisits);
    }

    [Fact]
    public async Task AMembershipPastItsTerm_IsNotAFailure()
    {
        var m = Held(validDays: 1);

        var taken = await Handler().HandleAsync(
            new ConsumeLateCancelVisitCommand(_tenant, m.Id, Guid.NewGuid(), Today.AddDays(10)), CancellationToken.None);

        Assert.False(taken);
    }

    [Fact]
    public async Task AMembershipThatIsGone_IsNotAFailure()
    {
        _repository.FindAsync(Arg.Any<MembershipId>(), _tenant, Arg.Any<CancellationToken>()).Returns((Membership?)null);

        var taken = await Handler().HandleAsync(
            new ConsumeLateCancelVisitCommand(_tenant, MembershipId.New(), Guid.NewGuid(), Today), CancellationToken.None);

        Assert.False(taken);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
