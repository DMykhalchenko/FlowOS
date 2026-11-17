using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Leasing;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #4626 / DEC-098 — the handler that keeps Scheduling's copy of Leasing's live grants current.
//
// The payload is produced by SERIALIZING THE REAL EVENT, never by hand-writing the JSON the handler
// happens to expect. That is the whole point of this test: the two sides are a record in one module and a
// private decoder in another, connected by nothing the compiler checks, so a renamed field or a re-shaped
// value object would break the live drain while a self-shaped fixture stayed green.
public sealed class LeasedHostGrantProjectionHandlerTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly HostLeaseId _leaseId = HostLeaseId.New();
    private readonly Guid _hallId = Guid.NewGuid();
    private readonly DateTimeOffset _from = new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly DateTimeOffset _to = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private OutboxMessage ActivatedMessage(bool forRentalWindow = false) =>
        OutboxMessage.For(
            _tenant,
            typeof(HostLeaseActivated).FullName!,
            JsonSerializer.Serialize(new HostLeaseActivated(
                _leaseId, _tenant, _teacher, _hallId, _from, _to, 50_000, forRentalWindow, DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    // A message written before the marker existed: the same payload with no ForRentalWindow in it.
    private OutboxMessage ActivatedMessageWithoutTheMarker(DateTimeOffset from, DateTimeOffset to) =>
        OutboxMessage.For(
            _tenant,
            typeof(HostLeaseActivated).FullName!,
            JsonSerializer.Serialize(new
            {
                HostLeaseId = new { Value = _leaseId.Value },
                TenantId = new { Value = _tenant.Value },
                GranteeActorId = new { Value = _teacher.Value },
                HallId = _hallId,
                EffectiveFromUtc = from,
                EffectiveToUtc = to,
                RateKopecks = 0L,
                OccurredAt = _from,
            }),
            _from);

    private async Task<LeasedHostGrant> ProjectedAsync(OutboxMessage message)
    {
        var grants = Substitute.For<ILeasedHostGrantRepository>();
        grants.FindAsync(_leaseId.Value, Arg.Any<CancellationToken>()).Returns((LeasedHostGrant?)null);
        grants.TryAddAsync(Arg.Any<LeasedHostGrant>(), Arg.Any<CancellationToken>()).Returns(true);

        await new LeasedHostGrantOnLeaseActivatedHandler(grants, TimeProvider.System).HandleAsync(message, CancellationToken.None);

        return (LeasedHostGrant)grants.ReceivedCalls()
            .Single(c => c.GetMethodInfo().Name == nameof(ILeasedHostGrantRepository.TryAddAsync))
            .GetArguments()[0]!;
    }

    // #7918 — the marker travels from the event into the projection, whichever way it is set.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Activation_KeepsTheRentalWindowMarkerOfTheEvent(bool forRentalWindow)
    {
        var projected = await ProjectedAsync(ActivatedMessage(forRentalWindow));

        Assert.Equal(forRentalWindow, projected.ForRentalWindow);
    }

    // A message still waiting in the outbox from before the marker: a window of up to a day is read as a rental (rentals never cross
    // midnight), a longer one as a standing grant.
    [Fact]
    public async Task ActivationWithoutTheMarker_ReadsAMonthAsAStandingGrant_AndAnHourAsARental()
    {
        var month = await ProjectedAsync(ActivatedMessageWithoutTheMarker(_from, _from.AddDays(30)));
        var hour = await ProjectedAsync(ActivatedMessageWithoutTheMarker(_from.AddHours(10), _from.AddHours(11)));

        Assert.False(month.ForRentalWindow);
        Assert.True(hour.ForRentalWindow);
    }

    private OutboxMessage EndedMessage() =>
        OutboxMessage.For(
            _tenant,
            typeof(HostLeaseEnded).FullName!,
            JsonSerializer.Serialize(new HostLeaseEnded(
                _leaseId, _tenant, _teacher, _hallId, "venue_closed", DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    [Fact]
    public async Task Activation_ProjectsAGrantScheduleSlotCreationCanRead()
    {
        var grants = Substitute.For<ILeasedHostGrantRepository>();
        grants.FindAsync(_leaseId.Value, Arg.Any<CancellationToken>()).Returns((LeasedHostGrant?)null);
        grants.TryAddAsync(Arg.Any<LeasedHostGrant>(), Arg.Any<CancellationToken>()).Returns(true);
        var handler = new LeasedHostGrantOnLeaseActivatedHandler(grants, TimeProvider.System);

        await handler.HandleAsync(ActivatedMessage(), CancellationToken.None);

        var projected = grants.ReceivedCalls()
            .Single(c => c.GetMethodInfo().Name == nameof(ILeasedHostGrantRepository.TryAddAsync))
            .GetArguments()[0] as LeasedHostGrant;

        Assert.NotNull(projected);
        Assert.Equal(_leaseId.Value, projected.HostLeaseId);
        Assert.Equal(_tenant, projected.TenantId);
        Assert.Equal(_teacher, projected.GranteeActorId);
        Assert.Equal(new HallId(_hallId), projected.HallId);
        Assert.Equal(50_000, projected.RateKopecks);
        Assert.True(projected.AuthorisesAt(_from.AddDays(1), new HallId(_hallId)));
        // TryAddAsync saves inside itself: the handler does not save a second time.
        await grants.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // The outbox delivers at least once. A redelivered activation must leave ONE row saying the same
    // thing, not a second grant for the same lease.
    [Fact]
    public async Task Activation_IsIdempotent_RefreshingTheExistingRowInsteadOfAddingASecond()
    {
        var existing = LeasedHostGrant.Project(
            _leaseId.Value, _tenant, _teacher, hallId: null, rateKopecks: 0, _from, _from.AddDays(1), DateTimeOffset.UtcNow);
        var grants = Substitute.For<ILeasedHostGrantRepository>();
        grants.FindAsync(_leaseId.Value, Arg.Any<CancellationToken>()).Returns(existing);
        var handler = new LeasedHostGrantOnLeaseActivatedHandler(grants, TimeProvider.System);

        await handler.HandleAsync(ActivatedMessage(), CancellationToken.None);

        await grants.DidNotReceive().TryAddAsync(Arg.Any<LeasedHostGrant>(), Arg.Any<CancellationToken>());
        Assert.Equal(new HallId(_hallId), existing.HallId);
        Assert.Equal(_to, existing.EffectiveToUtc);
        // #4647 — the rate is what the raiser reads, so a refresh that dropped it would leave every
        // later charge at zero, which the raiser reads as "free lease" and silently skips.
        Assert.Equal(50_000, existing.RateKopecks);
    }

    [Fact]
    public async Task Ending_RemovesTheGrant()
    {
        var existing = LeasedHostGrant.Project(
            _leaseId.Value, _tenant, _teacher, new HallId(_hallId), rateKopecks: 50_000, _from, _to, DateTimeOffset.UtcNow);
        var grants = Substitute.For<ILeasedHostGrantRepository>();
        grants.FindAsync(_leaseId.Value, Arg.Any<CancellationToken>()).Returns(existing);
        var handler = new LeasedHostGrantOnLeaseEndedHandler(grants);

        await handler.HandleAsync(EndedMessage(), CancellationToken.None);

        Assert.NotNull(existing.EndedAtUtc);
        Assert.False(existing.AuthorisesAt(_from.AddDays(1), new HallId(_hallId)));
        await grants.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // #4652 — "no row" used to be read as "already gone, nothing to do". It is not: it also covers the
    // case where the ACTIVATION has not landed yet because it threw, and its retry is still ahead. So the
    // ending writes a tombstone rather than doing nothing, and that row is what refuses the retry.
    [Fact]
    public async Task Ending_WithNoRowYet_WritesATombstoneForTheActivationStillToCome()
    {
        var grants = Substitute.For<ILeasedHostGrantRepository>();
        grants.FindAsync(_leaseId.Value, Arg.Any<CancellationToken>()).Returns((LeasedHostGrant?)null);
        grants.TryAddAsync(Arg.Any<LeasedHostGrant>(), Arg.Any<CancellationToken>()).Returns(true);
        var handler = new LeasedHostGrantOnLeaseEndedHandler(grants);

        await handler.HandleAsync(EndedMessage(), CancellationToken.None);

        // #4652 — nothing to mark, so the ending leaves a TOMBSTONE for the activation still to come.
        var tombstone = grants.ReceivedCalls()
            .Single(c => c.GetMethodInfo().Name == nameof(ILeasedHostGrantRepository.TryAddAsync))
            .GetArguments()[0] as LeasedHostGrant;

        Assert.NotNull(tombstone);
        Assert.NotNull(tombstone.EndedAtUtc);
        Assert.False(tombstone.AuthorisesAt(_from.AddDays(1), new HallId(_hallId)));
        await grants.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // #7756 — two drains may hold one message; the loser finds no row, loses the insert, and must apply its change to
    // the row the winner wrote rather than fail on the duplicate.
    [Fact]
    public async Task Activation_ThatLostTheInsertRace_RefreshesTheRowTheWinnerWrote()
    {
        var winners = LeasedHostGrant.Project(
            _leaseId.Value, _tenant, _teacher, hallId: null, rateKopecks: 0, _from, _from.AddDays(1), DateTimeOffset.UtcNow);
        var grants = Substitute.For<ILeasedHostGrantRepository>();
        grants.FindAsync(_leaseId.Value, Arg.Any<CancellationToken>()).Returns((LeasedHostGrant?)null, winners);
        grants.TryAddAsync(Arg.Any<LeasedHostGrant>(), Arg.Any<CancellationToken>()).Returns(false);

        await new LeasedHostGrantOnLeaseActivatedHandler(grants, TimeProvider.System)
            .HandleAsync(ActivatedMessage(), CancellationToken.None);

        Assert.Equal(50_000, winners.RateKopecks);
        await grants.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ending_ThatLostTheInsertRace_MarksTheRowTheWinnerWrote()
    {
        var winners = LeasedHostGrant.Project(
            _leaseId.Value, _tenant, _teacher, hallId: null, rateKopecks: 0, _from, _from.AddDays(1), DateTimeOffset.UtcNow);
        var grants = Substitute.For<ILeasedHostGrantRepository>();
        grants.FindAsync(_leaseId.Value, Arg.Any<CancellationToken>()).Returns((LeasedHostGrant?)null, winners);
        grants.TryAddAsync(Arg.Any<LeasedHostGrant>(), Arg.Any<CancellationToken>()).Returns(false);

        await new LeasedHostGrantOnLeaseEndedHandler(grants).HandleAsync(EndedMessage(), CancellationToken.None);

        Assert.NotNull(winners.EndedAtUtc);
        await grants.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // #4652 — THE defect this projection had. OutboxDrainer continues past a failed message, so an
    // activation that throws once is retried AFTER its own ending has already drained and been stamped
    // handled. With the ending applied as a DELETE, that retry found nothing, re-created the grant, and
    // no event remained that could ever remove it again: an ended lease kept authorising slot creation
    // and kept raising rent until EffectiveToUtc.
    [Fact]
    public async Task AnActivationRetriedAfterItsOwnEndingDrained_DoesNotResurrectTheGrant()
    {
        var store = new Dictionary<Guid, LeasedHostGrant>();
        var grants = Substitute.For<ILeasedHostGrantRepository>();
        grants.FindAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(ci => store.GetValueOrDefault(ci.Arg<Guid>()));
        grants.TryAddAsync(Arg.Any<LeasedHostGrant>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                store[ci.Arg<LeasedHostGrant>().HostLeaseId] = ci.Arg<LeasedHostGrant>();
                return true;
            });

        // The activation threw on its first attempt, so it wrote nothing. The ending drains next.
        await new LeasedHostGrantOnLeaseEndedHandler(grants).HandleAsync(EndedMessage(), CancellationToken.None);

        // ...and now the activation is retried.
        await new LeasedHostGrantOnLeaseActivatedHandler(grants, TimeProvider.System)
            .HandleAsync(ActivatedMessage(), CancellationToken.None);

        var row = Assert.Single(store.Values);
        Assert.NotNull(row.EndedAtUtc);
        Assert.False(row.AuthorisesAt(_from.AddDays(1), new HallId(_hallId)));
    }

    // The other order, and the one that reads as ordinary: the activation landed, then the ending. The
    // row must stop authorising, and a redelivered activation must not restore it.
    [Fact]
    public async Task AnEndedGrant_IsNotRestoredByARedeliveredActivation()
    {
        var existing = LeasedHostGrant.Project(
            _leaseId.Value, _tenant, _teacher, new HallId(_hallId), 50_000, _from, _to, DateTimeOffset.UtcNow);
        var grants = Substitute.For<ILeasedHostGrantRepository>();
        grants.FindAsync(_leaseId.Value, Arg.Any<CancellationToken>()).Returns(existing);

        await new LeasedHostGrantOnLeaseEndedHandler(grants).HandleAsync(EndedMessage(), CancellationToken.None);
        await new LeasedHostGrantOnLeaseActivatedHandler(grants, TimeProvider.System)
            .HandleAsync(ActivatedMessage(), CancellationToken.None);

        Assert.NotNull(existing.EndedAtUtc);
        Assert.False(existing.AuthorisesAt(_from.AddDays(1), new HallId(_hallId)));
        await grants.DidNotReceive().TryAddAsync(Arg.Any<LeasedHostGrant>(), Arg.Any<CancellationToken>());
    }

    // A redelivered ENDING must not move the moment the row says the lease ended.
    [Fact]
    public async Task ARedeliveredEnding_DoesNotMoveTheRecordedEnding()
    {
        var existing = LeasedHostGrant.Project(
            _leaseId.Value, _tenant, _teacher, new HallId(_hallId), 50_000, _from, _to, DateTimeOffset.UtcNow);
        var grants = Substitute.For<ILeasedHostGrantRepository>();
        grants.FindAsync(_leaseId.Value, Arg.Any<CancellationToken>()).Returns(existing);
        var handler = new LeasedHostGrantOnLeaseEndedHandler(grants);

        await handler.HandleAsync(EndedMessage(), CancellationToken.None);
        var first = existing.EndedAtUtc;
        await handler.HandleAsync(EndedMessage(), CancellationToken.None);

        Assert.Equal(first, existing.EndedAtUtc);
    }
}
