// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Tests.TestKit;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #5064 — Payment carried no concurrency token, so PaymentExpiryWorker (a presumption sweep) and any
// authoritative settlement path (a webhook, the reconcile sweep, the host's manual Accept) could each
// load the SAME row Pending in separate DbContext scopes and both commit. Last write won the Status
// column, and — the expensive part — BOTH sets of domain events reached the outbox, because each
// DbContext drains whatever it is tracking at ITS OWN SaveChanges. `PaymentExpired` AND
// `PaymentCompleted` could both publish for one row, releasing a seat and cancelling a membership for a
// payment that was actually charged.
//
// Against a real database, and it could not be otherwise, same reasoning as DuplicateOrderIdRaceTests:
// the whole claim is about PostgreSQL's own `xmin` system column rejecting a stale UPDATE. An in-memory
// fake has no such column to race against.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class PaymentConcurrencyRaceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_concurrency_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();

        // The outbox table is owned by another module's migration, so this one has to be told to build it.
        await OutboxSchema.EnsureCreatedAsync(_connectionString);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // THE INTERCEPTOR IS THE POINT, not a detail of the fixture — same note as DuplicateOrderIdRaceTests.
    // Without it, neither Expire() nor MarkCompleted() ever produces an outbox row, and every assertion
    // about which writer's events landed (or didn't) would pass vacuously.
    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_connectionString)
            .AddInterceptors(new DomainEventOutboxInterceptor(TimeProvider.System))
            .Options;

    private async Task<int> OutboxRowCountAsync(string shortEventTypeName)
    {
        await using var log = new OutboxDbContext(
            new DbContextOptionsBuilder<OutboxDbContext>().UseNpgsql(_connectionString).Options);
        return await log.Messages.CountAsync(m => m.EventType.EndsWith("." + shortEventTypeName));
    }

    private static readonly TenantId Tenant = TenantId.New();

    private async Task<PaymentId> APendingPaymentAsync(string providerOrderRef)
    {
        await using var ctx = new PaymentsDbContext(Options());
        var order = Order.Create(
            Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()),
            providerOrderRef, 10000, "Хатха-йога", DateTimeOffset.UtcNow);
        ctx.Orders.Add(order);

        var payment = Payment.Create(
            Tenant, order.Id, PaymentClientId.ForCrmClient(Guid.NewGuid()), providerOrderRef,
            10000, "Хатха-йога", provider: PaymentProvider.LiqPay);
        ctx.Payments.Add(payment);

        await ctx.SaveChangesAsync();
        return payment.Id;
    }

    // THE REGRESSION. Two contexts, as an expiry-sweep tick and a webhook callback truly are: neither
    // knows about the other, both load the row Pending, both mutate, both commit. Before #5064 both
    // writes would have landed (last one wins the column) and both event sets would have reached the
    // outbox. After it, exactly one commits and exactly one event set is published.
    [Fact]
    public async Task TheLoserOfAStatusRace_IsToldItLost_AndItsEventsNeverReachTheOutbox()
    {
        var paymentId = await APendingPaymentAsync("order-5064-race");

        await using var sweepCtx = new PaymentsDbContext(Options());
        await using var webhookCtx = new PaymentsDbContext(Options());

        var sweepRepo = new PaymentRepository(sweepCtx);
        var webhookRepo = new PaymentRepository(webhookCtx);

        var forSweep = await sweepRepo.FindAsync(paymentId, Tenant, CancellationToken.None);
        var forWebhook = await webhookRepo.FindAsync(paymentId, Tenant, CancellationToken.None);
        Assert.NotNull(forSweep);
        Assert.NotNull(forWebhook);

        var now = DateTimeOffset.UtcNow;
        forSweep!.Expire(now);
        forWebhook!.MarkCompleted("{}", now);

        var results = await Task.WhenAll(
            sweepRepo.TrySaveConcurrentlyAsync(forSweep, CancellationToken.None),
            webhookRepo.TrySaveConcurrentlyAsync(forWebhook, CancellationToken.None));

        // Exactly one writer wins — which one is not the claim (a true race can go either way); that
        // only one does, and the outbox agrees with the row, is.
        Assert.Single(results, r => r);
        Assert.Single(results, r => !r);

        await using var reader = new PaymentsDbContext(Options());
        var stored = await reader.Payments.SingleAsync(p => p.Id == paymentId);

        var sweepWon = results[0];
        Assert.Equal(sweepWon ? PaymentStatus.Expired : PaymentStatus.Completed, stored.Status);

        // The expensive part of the bug: only the WINNER's event may exist. Before #5064 both would.
        var expiredCount = await OutboxRowCountAsync(nameof(PaymentExpired));
        var completedCount = await OutboxRowCountAsync(nameof(PaymentCompleted));
        Assert.Equal(sweepWon ? 1 : 0, expiredCount);
        Assert.Equal(sweepWon ? 0 : 1, completedCount);
    }

    // A losing attempt must leave nothing tracked that a later commit on the SAME scope would replay —
    // same discipline as DuplicateOrderIdRaceTests.ALosingAttempt_LeavesNothingTrackedForTheNextCommit,
    // and the reason ExpireStalePaymentsHandler/ReconcileMonobankInvoicesHandler can safely continue a
    // BATCH after one row's conflict: the failed row is detached, not left dirty for the next row's save.
    [Fact]
    public async Task ALosingAttempt_LeavesTheContextCleanForTheNextRowInTheSameBatch()
    {
        var raced = await APendingPaymentAsync("order-5064-batch-a");
        var sibling = await APendingPaymentAsync("order-5064-batch-b");

        // A single sweep SCOPE processing a BATCH: both rows are read Pending up front, exactly as
        // ExpireStalePaymentsHandler's own "read the whole batch, then iterate" shape does — this is
        // what makes the sweep's copy of `raced` genuinely STALE once the winner below commits.
        await using var sweep = new PaymentsDbContext(Options());
        var sweepRepo = new PaymentRepository(sweep);
        var racedInSweep = await sweepRepo.FindAsync(raced, Tenant, CancellationToken.None);
        var siblingInSweep = await sweepRepo.FindAsync(sibling, Tenant, CancellationToken.None);

        // Meanwhile, in a SEPARATE scope, an authoritative writer settles `raced` first.
        await using (var winner = new PaymentsDbContext(Options()))
        {
            var winnerPayment = await new PaymentRepository(winner).FindAsync(raced, Tenant, CancellationToken.None);
            winnerPayment!.MarkCompleted("{}", DateTimeOffset.UtcNow);
            await new PaymentRepository(winner).TrySaveConcurrentlyAsync(winnerPayment, CancellationToken.None);
        }

        // Row 1 (raced): the sweep's in-memory copy is stale Pending, so Expire() itself still accepts
        // it — the conflict is caught only at the WRITE, exactly as it would be for a real sweep tick.
        racedInSweep!.Expire(DateTimeOffset.UtcNow);
        Assert.False(await sweepRepo.TrySaveConcurrentlyAsync(racedInSweep, CancellationToken.None));

        // The failed row must not still be tracked as Modified — if it were, the NEXT SaveChanges on
        // this same scope would try to write it again and fail again, poisoning every row behind it.
        Assert.DoesNotContain(sweep.ChangeTracker.Entries(), e => e.State == EntityState.Modified);

        // Row 2 (sibling): untouched by anyone else, and still settles in the SAME sweep scope — one
        // row's conflict must not poison the rest of the batch.
        siblingInSweep!.Expire(DateTimeOffset.UtcNow);
        Assert.True(await sweepRepo.TrySaveConcurrentlyAsync(siblingInSweep, CancellationToken.None));

        await using var reader = new PaymentsDbContext(Options());
        Assert.Equal(PaymentStatus.Completed, (await reader.Payments.SingleAsync(p => p.Id == raced)).Status);
        Assert.Equal(PaymentStatus.Expired, (await reader.Payments.SingleAsync(p => p.Id == sibling)).Status);
    }

    // #12366 — a settlement that threw half way must not ride along with the next row's commit.
    [Fact]
    public async Task DiscardUnsaved_KeepsAHalfAppliedRowOutOfTheNextCommit()
    {
        var broken = await APendingPaymentAsync("order-12366-broken");
        var sibling = await APendingPaymentAsync("order-12366-sibling");

        await using var sweep = new PaymentsDbContext(Options());
        var repo = new PaymentRepository(sweep);
        var brokenInSweep = await repo.FindAsync(broken, Tenant, CancellationToken.None);
        var siblingInSweep = await repo.FindAsync(sibling, Tenant, CancellationToken.None);

        brokenInSweep!.MarkCompleted("{}", brokenInSweep.CreatedAt);
        repo.DiscardUnsaved();

        siblingInSweep!.Expire(siblingInSweep.CreatedAt);
        Assert.True(await repo.TrySaveConcurrentlyAsync(siblingInSweep, CancellationToken.None));

        await using var reader = new PaymentsDbContext(Options());
        Assert.Equal(PaymentStatus.Pending, (await reader.Payments.SingleAsync(p => p.Id == broken)).Status);
        Assert.Equal(PaymentStatus.Expired, (await reader.Payments.SingleAsync(p => p.Id == sibling)).Status);
    }
}
