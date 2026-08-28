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

    private OutboxMessage ActivatedMessage() =>
        OutboxMessage.For(
            _tenant,
            typeof(HostLeaseActivated).FullName!,
            JsonSerializer.Serialize(new HostLeaseActivated(
                _leaseId, _tenant, _teacher, _hallId, _from, _to, 50_000, DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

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
        var handler = new LeasedHostGrantOnLeaseActivatedHandler(grants, TimeProvider.System);

        await handler.HandleAsync(ActivatedMessage(), CancellationToken.None);

        var projected = grants.ReceivedCalls()
            .Single(c => c.GetMethodInfo().Name == nameof(ILeasedHostGrantRepository.Add))
            .GetArguments()[0] as LeasedHostGrant;

        Assert.NotNull(projected);
        Assert.Equal(_leaseId.Value, projected.HostLeaseId);
        Assert.Equal(_tenant, projected.TenantId);
        Assert.Equal(_teacher, projected.GranteeActorId);
        Assert.Equal(new HallId(_hallId), projected.HallId);
        Assert.Equal(50_000, projected.RateKopecks);
        Assert.True(projected.AuthorisesAt(_from.AddDays(1), new HallId(_hallId)));
        await grants.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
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

        grants.DidNotReceive().Add(Arg.Any<LeasedHostGrant>());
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

        grants.Received(1).Remove(existing);
        await grants.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // Already gone is the SUCCESS case: a redelivered ending is a no-op, not a crash that would make the
    // drain retry forever.
    [Fact]
    public async Task Ending_AGrantThatIsAlreadyGone_DoesNothing()
    {
        var grants = Substitute.For<ILeasedHostGrantRepository>();
        grants.FindAsync(_leaseId.Value, Arg.Any<CancellationToken>()).Returns((LeasedHostGrant?)null);
        var handler = new LeasedHostGrantOnLeaseEndedHandler(grants);

        await handler.HandleAsync(EndedMessage(), CancellationToken.None);

        grants.DidNotReceive().Remove(Arg.Any<LeasedHostGrant>());
        await grants.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
