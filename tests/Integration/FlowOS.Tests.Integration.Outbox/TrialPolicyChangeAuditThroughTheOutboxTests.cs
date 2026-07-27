using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Web.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #3250 (Epic #3237) — the trial-policy-change audit must travel by the REAL event log, not by a payload
// hand-shaped to agree with the handler (the exact defect #2555 documents). This test creates/changes a
// REAL TenantTrialPolicy, lets the REAL interceptor serialise the REAL TrialClassPolicySet into Postgres,
// and runs the REAL drainer against the handler's hardcoded EventType string — nothing here is told what
// the payload looks like. Four load-bearing links are covered end to end:
//   1. TrialClassPolicySet serialises into a shape TrialClassPolicyAuditHandler can read (enum-as-number,
//      value-object-as { "Value": guid }).
//   2. The type name the interceptor writes equals the string the handler subscribes with.
//   3. The drainer finds the subscriber and calls it.
//   4. The audit row PERSISTS in Postgres, read back from a fresh context.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class TrialPolicyChangeAuditThroughTheOutboxTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);
    private readonly TenantId _tenant = new(Guid.NewGuid());

    public TrialPolicyChangeAuditThroughTheOutboxTests(OutboxFixture db) => _db = db;

    private PaymentsDbContext Payments() => new(new DbContextOptionsBuilder<PaymentsDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task CreatingATrialPolicy_RecordsAnAuditRow_ThroughTheEventLog()
    {
        await using (var db = Payments())
        {
            db.TenantTrialPolicies.Add(
                TenantTrialPolicy.Create(_tenant, enabled: true, TrialPricingMode.Discounted, discountedPriceKopecks: 15000, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        var handled = await DrainAsync();

        Assert.Equal(1, handled);

        await using var fresh = Payments();
        var audit = await fresh.TrialPolicyChangeAudits.AsNoTracking()
            .SingleAsync(a => a.TenantId == _tenant);

        Assert.True(audit.Enabled);
        Assert.Equal(TrialPricingMode.Discounted, audit.Mode);
        Assert.Equal(15000, audit.DiscountedPriceKopecks);
        // First-time creation: nothing before it.
        Assert.Null(audit.PreviousEnabled);
        Assert.Null(audit.PreviousMode);
        Assert.Null(audit.PreviousDiscountedPriceKopecks);
    }

    [Fact]
    public async Task ChangingAnExistingPolicy_RecordsBeforeAndAfter()
    {
        await using (var db = Payments())
        {
            db.TenantTrialPolicies.Add(
                TenantTrialPolicy.Create(_tenant, enabled: false, TrialPricingMode.Free, discountedPriceKopecks: null, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }
        await DrainAsync();

        await using (var db = Payments())
        {
            var policy = await db.TenantTrialPolicies.SingleAsync(p => p.TenantId == _tenant);
            policy.Set(enabled: true, TrialPricingMode.Discounted, discountedPriceKopecks: 20000, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        }
        await DrainAsync();

        await using var fresh = Payments();
        var audits = await fresh.TrialPolicyChangeAudits.AsNoTracking()
            .Where(a => a.TenantId == _tenant)
            .ToListAsync();

        Assert.Equal(2, audits.Count);
        var change = Assert.Single(audits, a => a.PreviousMode != null);
        Assert.False(change.PreviousEnabled);
        Assert.Equal(TrialPricingMode.Free, change.PreviousMode);
        Assert.Null(change.PreviousDiscountedPriceKopecks);
        Assert.True(change.Enabled);
        Assert.Equal(TrialPricingMode.Discounted, change.Mode);
        Assert.Equal(20000, change.DiscountedPriceKopecks);
    }

    // Delivery is at-least-once: the drain WILL hand over the same change twice (a crash between the send
    // and the stamp is enough). The audit must not double-record — the writer dedups on the outbox id.
    [Fact]
    public async Task ReplayingTheSameChange_DoesNotDoubleAudit()
    {
        await using (var db = Payments())
        {
            db.TenantTrialPolicies.Add(
                TenantTrialPolicy.Create(_tenant, enabled: true, TrialPricingMode.Free, discountedPriceKopecks: null, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        await DrainAsync();
        await ResetHandledStampAsync();
        await DrainAsync();

        await using var fresh = Payments();
        var count = await fresh.TrialPolicyChangeAudits.AsNoTracking()
            .CountAsync(a => a.TenantId == _tenant);

        Assert.Equal(1, count);
    }

    // The real drainer, the real handler, the real writer, against the real database — hand-built rather
    // than resolved from Program.cs (so it does not prove DI registration; that belongs to the composition).
    private async Task<int> DrainAsync()
    {
        await using var paymentsDb = Payments();
        await using var log = Log();

        var handler = new TrialClassPolicyAuditHandler(new TrialPolicyChangeAuditWriter(paymentsDb));
        var drainer = new OutboxDrainer(log, [handler], TimeProvider.System, NullLogger<OutboxDrainer>.Instance);

        return await drainer.DrainAsync(batchSize: 50, CancellationToken.None);
    }

    private async Task ResetHandledStampAsync()
    {
        await using var log = Log();
        await log.Messages
            .Where(m => m.TenantId == _tenant && m.EventType.EndsWith("TrialClassPolicySet"))
            .ExecuteUpdateAsync(m => m.SetProperty(x => x.HandledAtUtc, (DateTimeOffset?)null));
    }
}
