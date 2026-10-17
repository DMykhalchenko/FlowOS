using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Web.Leasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #4652 — an ENDED lease came back and could never be removed again.
//
// The component suite can state the rule; only this can reproduce the mechanism, because the mechanism IS
// the drainer: OutboxDrainer catches a handler's exception, calls MarkFailed and CONTINUES to the next
// message. So a HostLeaseActivated that throws once does not hold up the HostLeaseEnded behind it — the
// ending drains, is stamped handled forever, and the activation's retry then arrives with nothing left
// that could ever undo it.
//
// Nothing here is told what to do: a real HostLease is accepted and ended, the real interceptor
// serialises both events in commit order, and the real drainer routes them by type name. The only thing
// arranged is the failure itself — one throw on the activation's first attempt, which is the transient
// error (a deadlock, a connection blip) this is all about.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class LeasedHostGrantThroughTheOutboxTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);
    private readonly TenantId _tenant = new(Guid.NewGuid());
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly Guid _hall = Guid.NewGuid();

    public LeasedHostGrantThroughTheOutboxTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Scheduling() => new(new DbContextOptionsBuilder<SchedulingDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private LeasingDbContext Leasing() => new(new DbContextOptionsBuilder<LeasingDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task AnActivationThatThrewOnce_AndIsRetriedAfterItsEndingDrained_DoesNotResurrectTheGrant()
    {
        await AcceptAndEndALeaseAsync();

        // First drain: the activation throws, the ending goes through behind it and is stamped handled.
        var handled = await DrainAsync(failActivationOnce: true);
        Assert.Equal(1, handled);

        // Second drain: the activation is retried. There is no ending left to run after it.
        await DrainAsync(failActivationOnce: false);

        var grant = await GrantAsync();
        Assert.NotNull(grant);
        Assert.NotNull(grant.EndedAtUtc);
        Assert.False(grant.AuthorisesAt(DateTimeOffset.UtcNow, new HallId(_hall)));
    }

    // The ordinary order, which always worked and must keep working: both events drain cleanly, and the
    // grant stops authorising.
    [Fact]
    public async Task AnEndedLease_StopsAuthorising()
    {
        await AcceptAndEndALeaseAsync();

        await DrainAsync(failActivationOnce: false);

        var grant = await GrantAsync();
        Assert.NotNull(grant);
        Assert.NotNull(grant.EndedAtUtc);
        Assert.False(grant.AuthorisesAt(DateTimeOffset.UtcNow, new HallId(_hall)));
    }

    // A live lease still authorises — the control this suite needs, or "false" above would pass for every
    // reason including the projection never being written at all.
    [Fact]
    public async Task ALiveLease_Authorises()
    {
        await using (var leasing = Leasing())
        {
            var lease = ProposedLease();
            lease.Accept(DateTimeOffset.UtcNow);
            leasing.HostLeases.Add(lease);
            await leasing.SaveChangesAsync();
        }

        await DrainAsync(failActivationOnce: false);

        var grant = await GrantAsync();
        Assert.NotNull(grant);
        Assert.Null(grant.EndedAtUtc);
        Assert.True(grant.AuthorisesAt(DateTimeOffset.UtcNow, new HallId(_hall)));
    }

    private HostLease ProposedLease() => HostLease.Propose(
        _tenant, _teacher, _hall,
        new DateTimeOffset(DateTimeOffset.UtcNow.UtcDateTime.Date, TimeSpan.Zero), DateTimeOffset.UtcNow.AddDays(30),
        rateKopecks: 50_000, DateTimeOffset.UtcNow);

    // Two commits, so the two events land in the log in the order they became true.
    private async Task AcceptAndEndALeaseAsync()
    {
        HostLeaseId id;

        await using (var leasing = Leasing())
        {
            var lease = ProposedLease();
            lease.Accept(DateTimeOffset.UtcNow);
            leasing.HostLeases.Add(lease);
            await leasing.SaveChangesAsync();
            id = lease.Id;
        }

        await using (var leasing = Leasing())
        {
            var lease = await leasing.HostLeases.SingleAsync(l => l.Id == id);
            lease.End("venue_closed", DateTimeOffset.UtcNow);
            await leasing.SaveChangesAsync();
        }
    }

    // The OTHER failure mode, and the one the tombstone actually exists for. Above, the activation threw
    // at SAVE — after Add — so its row stayed tracked on the shared DbContext and the ending FOUND it.
    // Here the activation throws on its READ, before anything is tracked, so the ending genuinely sees no
    // row: it must leave a tombstone, or the retry behind it has nothing to collide with.
    //
    // This distinction is not academic. The first version of this suite was green with the tombstone
    // branch deleted — it never reached it, and would have reported a fix that was not there.
    [Fact]
    public async Task AnActivationThatThrewBeforeWritingAnything_StillCannotResurrectTheGrant()
    {
        await AcceptAndEndALeaseAsync();

        var handled = await DrainAsync(failActivationOnce: false, failFirstRead: true);
        Assert.Equal(1, handled);

        await DrainAsync(failActivationOnce: false, failFirstRead: false);

        var grant = await GrantAsync();
        Assert.NotNull(grant);
        Assert.NotNull(grant.EndedAtUtc);
        Assert.False(grant.AuthorisesAt(DateTimeOffset.UtcNow, new HallId(_hall)));
    }

    private async Task<int> DrainAsync(bool failActivationOnce, bool failFirstRead = false)
    {
        await using var scheduling = Scheduling();
        await using var log = Log();

        ILeasedHostGrantRepository grants = new LeasedHostGrantRepository(scheduling);
        if (failActivationOnce)
            grants = new ThrowsOnceOnSave(grants, scheduling);
        if (failFirstRead)
            grants = new ThrowsOnceOnRead(grants);

        var drainer = new OutboxDrainer(
            log,
            [
                new LeasedHostGrantOnLeaseActivatedHandler(grants, TimeProvider.System),
                new LeasedHostGrantOnLeaseEndedHandler(grants),
            ],
            TimeProvider.System,
            NullLogger<OutboxDrainer>.Instance);

        return await drainer.DrainAsync(batchSize: 50, CancellationToken.None);
    }

    private async Task<LeasedHostGrant?> GrantAsync()
    {
        await using var scheduling = Scheduling();
        return await scheduling.LeasedHostGrants.AsNoTracking()
            .SingleOrDefaultAsync(g => g.TenantId == _tenant);
    }

    // The transient failure, and nothing else: the first save throws, every save after it is real. The
    // activation is the first message in the batch, so this is the throw that lets the ending overtake it.
    private sealed class ThrowsOnceOnSave : ILeasedHostGrantRepository
    {
        private readonly ILeasedHostGrantRepository _inner;
        private readonly SchedulingDbContext _db;
        private bool _thrown;

        public ThrowsOnceOnSave(ILeasedHostGrantRepository inner, SchedulingDbContext db)
        {
            _inner = inner;
            _db = db;
        }

        public Task<IReadOnlyList<LeasedHostGrant>> ListForActorAsync(
            TenantId tenantId, PlatformActorId granteeActorId, DateTimeOffset asOfUtc, CancellationToken cancellationToken)
            => _inner.ListForActorAsync(tenantId, granteeActorId, asOfUtc, cancellationToken);

        public Task<IReadOnlyList<LeasedHostGrant>> ListForHallAsync(
            TenantId tenantId, HallId hallId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
            => _inner.ListForHallAsync(tenantId, hallId, fromUtc, toUtc, cancellationToken);

        public Task<LeasedHostGrant?> FindAsync(Guid hostLeaseId, CancellationToken cancellationToken)
            => _inner.FindAsync(hostLeaseId, cancellationToken);

        // The first add is the failure: the row is TRACKED on the shared context and its save throws, which is what the
        // ending behind it then finds through the change tracker. (TryAddAsync saves inside itself, so the wrapper
        // reproduces the failed save by tracking the row and throwing before delegating.)
        public Task<bool> TryAddAsync(LeasedHostGrant grant, CancellationToken cancellationToken)
        {
            if (!_thrown)
            {
                _thrown = true;
                _db.LeasedHostGrants.Add(grant);
                throw new InvalidOperationException("transient");
            }

            return _inner.TryAddAsync(grant, cancellationToken);
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => _inner.SaveChangesAsync(cancellationToken);
    }

    // Throws on the first READ, so the activation never reaches its Add and the shared DbContext tracks
    // nothing. That is what makes the ending behind it see a genuinely empty table.
    private sealed class ThrowsOnceOnRead : ILeasedHostGrantRepository
    {
        private readonly ILeasedHostGrantRepository _inner;
        private bool _thrown;

        public ThrowsOnceOnRead(ILeasedHostGrantRepository inner) => _inner = inner;

        public Task<IReadOnlyList<LeasedHostGrant>> ListForActorAsync(
            TenantId tenantId, PlatformActorId granteeActorId, DateTimeOffset asOfUtc, CancellationToken cancellationToken)
            => _inner.ListForActorAsync(tenantId, granteeActorId, asOfUtc, cancellationToken);

        public Task<IReadOnlyList<LeasedHostGrant>> ListForHallAsync(
            TenantId tenantId, HallId hallId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
            => _inner.ListForHallAsync(tenantId, hallId, fromUtc, toUtc, cancellationToken);

        public Task<LeasedHostGrant?> FindAsync(Guid hostLeaseId, CancellationToken cancellationToken)
        {
            if (!_thrown)
            {
                _thrown = true;
                throw new InvalidOperationException("transient");
            }

            return _inner.FindAsync(hostLeaseId, cancellationToken);
        }

        public Task<bool> TryAddAsync(LeasedHostGrant grant, CancellationToken cancellationToken)
            => _inner.TryAddAsync(grant, cancellationToken);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
            => _inner.SaveChangesAsync(cancellationToken);
    }
}
