using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Audit;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Web.Leasing;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #7756 — the second of the two mechanisms: delivery stays at least once, so a subscriber that loses a race to a
// concurrent delivery of the SAME message must end where the winner ended, not fail on the duplicate key.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class RedeliveryIdempotencyTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public RedeliveryIdempotencyTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Scheduling() => new(new DbContextOptionsBuilder<SchedulingDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private PaymentsDbContext Payments() => new(new DbContextOptionsBuilder<PaymentsDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    // A repository whose FIRST Find answers «no row» even though the winner has already written it — which is exactly
    // what the loser of the race saw. Everything else is the real repository over a real database, so the unique
    // violation that follows is PostgreSQL's own, not a stub's.
    private sealed class LoserOfTheRace(ILeasedHostGrantRepository real) : ILeasedHostGrantRepository
    {
        private bool _firstFind = true;

        public Task<IReadOnlyList<LeasedHostGrant>> ListForActorAsync(TenantId t, PlatformActorId a, DateTimeOffset at, CancellationToken ct)
            => real.ListForActorAsync(t, a, at, ct);

        public Task<IReadOnlyList<LeasedHostGrant>> ListForHallAsync(TenantId t, HallId h, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => real.ListForHallAsync(t, h, from, to, ct);

        public Task<LeasedHostGrant?> FindAsync(Guid id, CancellationToken ct)
        {
            if (!_firstFind)
                return real.FindAsync(id, ct);
            _firstFind = false;
            return Task.FromResult<LeasedHostGrant?>(null);
        }

        public Task<bool> TryAddAsync(LeasedHostGrant grant, CancellationToken ct) => real.TryAddAsync(grant, ct);

        public Task SaveChangesAsync(CancellationToken ct) => real.SaveChangesAsync(ct);
    }

    [Fact]
    public async Task AnActivationThatLostTheRace_RefreshesTheWinnersRow_InsteadOfFailing()
    {
        var leaseId = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        var message = ActivatedMessage(leaseId, tenant);

        await using (var winner = Scheduling())
            await new LeasedHostGrantOnLeaseActivatedHandler(new LeasedHostGrantRepository(winner), TimeProvider.System)
                .HandleAsync(message, CancellationToken.None);

        await using (var loser = Scheduling())
            await new LeasedHostGrantOnLeaseActivatedHandler(new LoserOfTheRace(new LeasedHostGrantRepository(loser)), TimeProvider.System)
                .HandleAsync(message, CancellationToken.None);

        await using var read = Scheduling();
        Assert.Single(await read.LeasedHostGrants.Where(g => g.HostLeaseId == leaseId).ToListAsync());
    }

    [Fact]
    public async Task AnEndingThatLostTheRace_MarksTheWinnersRowEnded_InsteadOfFailing()
    {
        var leaseId = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        var ended = EndedMessage(leaseId, tenant);

        await using (var winner = Scheduling())
            await new LeasedHostGrantOnLeaseEndedHandler(new LeasedHostGrantRepository(winner)).HandleAsync(ended, CancellationToken.None);

        await using (var loser = Scheduling())
            await new LeasedHostGrantOnLeaseEndedHandler(new LoserOfTheRace(new LeasedHostGrantRepository(loser))).HandleAsync(ended, CancellationToken.None);

        await using var read = Scheduling();
        var row = Assert.Single(await read.LeasedHostGrants.Where(g => g.HostLeaseId == leaseId).ToListAsync());
        Assert.NotNull(row.EndedAtUtc);
    }

    [Fact]
    public async Task TheSameAuditMessage_RecordedConcurrently_LeavesOneRow_AndNobodyThrows()
    {
        var sourceMessage = Guid.NewGuid();
        var tenant = new TenantId(Guid.NewGuid());
        var entry = new TrialPolicyChangeAuditEntry(
            sourceMessage, tenant, true, TrialPricingMode.Discounted, 15000, null, null, null, DateTimeOffset.UtcNow);

        // Twenty deliveries of one message at once: the unique index on the source message is the only thing that can
        // stop a second row, and the check before the insert cannot see a row that is not committed yet.
        await Task.WhenAll(Enumerable.Range(0, 20).Select(async _ =>
        {
            await using var db = Payments();
            await new TrialPolicyChangeAuditWriter(db).RecordAsync(entry, CancellationToken.None);
        }));

        await using var read = Payments();
        Assert.Equal(1, await read.TrialPolicyChangeAudits.CountAsync(a => a.SourceOutboxMessageId == sourceMessage));
    }

    private static OutboxMessage ActivatedMessage(Guid leaseId, Guid tenant) => Message(
        typeof(FlowOS.Modules.Leasing.Domain.Events.HostLeaseActivated).FullName!,
        new
        {
            HostLeaseId = new { Value = leaseId },
            TenantId = new { Value = tenant },
            GranteeActorId = new { Value = Guid.NewGuid() },
            HallId = (Guid?)Guid.NewGuid(),
            EffectiveFromUtc = DateTimeOffset.UtcNow,
            EffectiveToUtc = DateTimeOffset.UtcNow.AddDays(30),
            RateKopecks = 50_000L,
            OccurredAt = DateTimeOffset.UtcNow,
        });

    private static OutboxMessage EndedMessage(Guid leaseId, Guid tenant) => Message(
        typeof(FlowOS.Modules.Leasing.Domain.Events.HostLeaseEnded).FullName!,
        new
        {
            HostLeaseId = new { Value = leaseId },
            TenantId = new { Value = tenant },
            GranteeActorId = new { Value = Guid.NewGuid() },
            HallId = (Guid?)null,
            ReasonCode = "ended",
            OccurredAt = DateTimeOffset.UtcNow,
        });

    private static OutboxMessage Message(string eventType, object payload)
    {
        var message = (OutboxMessage)Activator.CreateInstance(typeof(OutboxMessage), nonPublic: true)!;
        typeof(OutboxMessage).GetProperty(nameof(OutboxMessage.EventType))!.SetValue(message, eventType);
        typeof(OutboxMessage).GetProperty(nameof(OutboxMessage.Payload))!.SetValue(message, JsonSerializer.Serialize(payload));
        return message;
    }
}
