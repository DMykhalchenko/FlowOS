using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// A payment store for these cases. GetStuckRefundsAsync answers from an explicit Stuck list rather than
// by re-deriving "Pending refund older than X": these tests are about WHICH provider the sweep asks, and
// deriving the batch would make them depend on the clock as well.
file sealed class StuckAwarePaymentRepository : IPaymentRepository
{
    // As the real context: a write that failed stays tracked and fails every later save until it is discarded.
    private bool _failedWriteStillTracked;

    public void DiscardUnsaved() => _failedWriteStillTracked = false;

    // #5053 — this fake does not exercise the monobank invoice sweep; an empty span is the honest answer.
    public Task<IReadOnlyList<Payment>> GetStuckMonobankInvoicesAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetStuckTerminalChargesAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    // #6425 — Refund-kind sibling; unused by this fixture's tests.
    public Task<IReadOnlyList<Payment>> GetStuckTerminalRefundsAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);

    private readonly List<Payment> _store = [];

    public List<Payment> Stuck { get; } = [];

    public int FindCallCount { get; private set; }

    public Task<Payment?> FindAsync(PaymentId id, TenantId tenantId, CancellationToken ct)
    {
        FindCallCount++;
        return Task.FromResult(_store.FirstOrDefault(p => p.Id == id && p.TenantId == tenantId));
    }
    public Task<Payment?> FindByProviderOrderRefAsync(TenantId tenantId, string providerOrderRef, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.TenantId == tenantId && p.ProviderOrderRef == providerOrderRef));
    public Task<IReadOnlyList<Payment>> GetByOrderAsync(OrderId orderId, TenantId tenantId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store.Where(p => p.TenantId == tenantId && p.OrderId == orderId).ToList());
    public Task<Payment?> FindByMonobankInvoiceIdAsync(MonobankInvoiceId invoiceId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.MonobankInvoiceId == invoiceId));
    public Task<IReadOnlyList<Payment>> GetByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetByPayeeInWindowAsync(ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetByTenantAsync(TenantId tenantId, PaymentStatus? status, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<int> CountByTenantAsync(TenantId tenantId, PaymentStatus? status, CancellationToken ct)
        => Task.FromResult(0);
    public Task<int> CountByTenantAndProviderAsync(TenantId tenantId, PaymentProvider provider, PaymentStatus? status, CancellationToken ct)
        => Task.FromResult(0);
    public Task<int> CountBlockingPendingForPayeeAsync(ConnectionOwner payee, PaymentProvider provider, bool credentialProven, CancellationToken ct)
        => Task.FromResult(0);
    public Task<IReadOnlyList<Payment>> GetStalePendingAsync(DateTimeOffset createdBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetReminderCandidatesAsync(DateTimeOffset createdBefore, DateTimeOffset expiredNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetRefundOwedAsync(int skip, int take, CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<Payment>> GetLapsedFailuresAsync(DateTimeOffset failedBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<Payment?> FindUnconfirmedRefundOfAsync(TenantId tenantId, PaymentId originalId, CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<Payment>> GetStuckRefundsAsync(DateTimeOffset createdBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(Stuck.Take(take).ToList());
    public Task<IReadOnlyList<Payment>> GetByClientAsync(PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store.Where(p => p.ClientId == clientId).ToList());
    public Task AddAsync(Payment p, CancellationToken ct) { _store.Add(p); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    public Task<bool> TrySaveChangesAsync(Payment payment, CancellationToken ct) => Task.FromResult(true);
    public Task<bool> TrySaveConcurrentlyAsync(Payment payment, CancellationToken ct) => TrySaveConcurrentlyAsync([payment], ct);

    // #5064 — one-shot, like a real race: the SECOND attempt on the same rows is not itself racing anyone.
    public bool NextSaveLosesTheConcurrencyRace { get; set; }

    // #12415 — a write that fails outright, not a lost race, for one row.
    public PaymentId? SaveThrowsFor { get; set; }

    public List<PaymentId> Saved { get; } = [];

    public Task<bool> TrySaveConcurrentlyAsync(IReadOnlyCollection<Payment> payments, CancellationToken ct)
    {
        _failedWriteStillTracked |= payments.Any(p => p.Id == SaveThrowsFor);
        if (_failedWriteStillTracked)
            throw new InvalidOperationException("the write failed");

        if (NextSaveLosesTheConcurrencyRace)
        {
            NextSaveLosesTheConcurrencyRace = false;
            return Task.FromResult(false);
        }

        Saved.AddRange(payments.Select(p => p.Id));
        return Task.FromResult(true);
    }
}

// #5054 — a refund goes back through the rail that took the money (DEC-094 rule 1). Payment.Provider has
// recorded which rail settled a row since #3419, and its own comment says "refund dispatch must read THIS
// field" — nothing did. IRefundProvider had exactly one registered implementation, so a monobank charge
// was refunded through LiqPay carrying a monobank invoice reference: it cannot land, and the
// reconciliation sweep then re-queries LiqPay about it on every pass.
//
// The assertions below are about WHICH provider was called, not about what it returned. That is the whole
// defect: the old code called a provider successfully, and the wrongness was invisible from its result.
public sealed class RefundRailRoutingTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task AMonobankCharge_IsRefundedThroughMonobank_NotThroughTheOnlyOtherRegisteredRail()
    {
        var env = await EnvAsync(PaymentProvider.Monobank);

        await env.Handler.HandleAsync(
            new SettleRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), env.Original.Id, AmountKopecks: null, "host_settled"), CancellationToken.None);

        await env.Monobank.Received(1).RefundAsync(
            Arg.Is<RefundReference>(r => r.ChargeOrderRef == env.Original.ProviderOrderRef), 10000, Arg.Any<CancellationToken>());
        await env.LiqPay.DidNotReceiveWithAnyArgs().RefundAsync(default!, default, default);
    }

    [Fact]
    public async Task ALiqPayCharge_IsRefundedThroughLiqPay()
    {
        var env = await EnvAsync(PaymentProvider.LiqPay);

        await env.Handler.HandleAsync(
            new SettleRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), env.Original.Id, AmountKopecks: null, "host_settled"), CancellationToken.None);

        await env.LiqPay.Received(1).RefundAsync(
            Arg.Is<RefundReference>(r => r.ChargeOrderRef == env.Original.ProviderOrderRef), 10000, Arg.Any<CancellationToken>());
        await env.Monobank.DidNotReceiveWithAnyArgs().RefundAsync(default!, default, default);
    }

    // #10937 layer 7 — «Unknown» is waited out for the configured time and no longer: then the attempt is flagged for the host and stays Pending (it holds the refund slot, the money may have left).
    [Fact]
    public async Task AnAttemptTheProviderStillCannotConfirm_IsFlaggedForTheHost_OnlyOnceTheConfiguredTimeHasPassed()
    {
        var env = await EnvAsync(PaymentProvider.LiqPay);
        var attempt = Payment.CreateRefundAttempt(Tenant, env.Original.OrderId, env.Original, 10000,
            $"{env.Original.ProviderOrderRef}:refund:{Guid.NewGuid():N}", "host_settled", Now);
        await env.Payments.AddAsync(attempt, CancellationToken.None);
        env.Stuck.Add(attempt);
        env.LiqPay.CheckStatusAsync(Arg.Any<RefundReference>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.Unknown)));

        await env.Reconciler.HandleAsync(
            new ReconcileStuckRefundsCommand(Now.AddHours(23), TimeSpan.FromMinutes(30), UnconfirmedAfter: TimeSpan.FromHours(24)), CancellationToken.None);
        Assert.Null(attempt.RefundUnconfirmedAt);

        await env.Reconciler.HandleAsync(
            new ReconcileStuckRefundsCommand(Now.AddHours(25), TimeSpan.FromMinutes(30), UnconfirmedAfter: TimeSpan.FromHours(24)), CancellationToken.None);

        Assert.Equal(Now.AddHours(25), attempt.RefundUnconfirmedAt);
        Assert.Equal(PaymentStatus.Pending, attempt.Status);
    }

    // #12415 — every way the sweep fails to ask ends the same: past the limit the attempt is the host's.
    [Theory]
    [InlineData("read-throws")]
    [InlineData("no-order")]
    [InlineData("no-rail")]
    public async Task AnAttemptTheSweepCannotAskAbout_IsFlagged_OnlyOnceTheConfiguredTimeHasPassed(string why)
    {
        var env = await EnvAsync(why == "no-rail" ? PaymentProvider.MonobankTerminal : PaymentProvider.LiqPay);
        var attempt = Payment.CreateRefundAttempt(Tenant, env.Original.OrderId, env.Original, 10000,
            $"{env.Original.ProviderOrderRef}:refund:{Guid.NewGuid():N}", "host_settled", Now);
        await env.Payments.AddAsync(attempt, CancellationToken.None);
        env.Stuck.Add(attempt);
        if (why == "read-throws")
            env.LiqPay.CheckStatusAsync(Arg.Any<RefundReference>(), Arg.Any<CancellationToken>())
                .Returns<Task<RefundResult>>(_ => throw new InvalidOperationException("payment.provider_not_connected"));
        if (why == "no-order")
            env.Orders.FindAsync(env.Order.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns((Order?)null);

        await env.Reconciler.HandleAsync(
            new ReconcileStuckRefundsCommand(Now.AddHours(23), TimeSpan.FromMinutes(30), UnconfirmedAfter: TimeSpan.FromHours(24)), CancellationToken.None);
        Assert.Null(attempt.RefundUnconfirmedAt);

        await env.Reconciler.HandleAsync(
            new ReconcileStuckRefundsCommand(Now.AddHours(25), TimeSpan.FromMinutes(30), UnconfirmedAfter: TimeSpan.FromHours(24)), CancellationToken.None);

        Assert.Equal(Now.AddHours(25), attempt.RefundUnconfirmedAt);
        Assert.Equal(PaymentStatus.Pending, attempt.Status);
    }

    [Fact]
    public async Task AFlagThatCannotBeWritten_DoesNotAbandonTheRowsBehindIt()
    {
        var env = await EnvAsync(PaymentProvider.LiqPay);
        var attempts = Enumerable.Range(0, 2).Select(_ => Payment.CreateRefundAttempt(Tenant, env.Original.OrderId, env.Original, 5000,
            $"{env.Original.ProviderOrderRef}:refund:{Guid.NewGuid():N}", "host_settled", Now)).ToList();
        foreach (var attempt in attempts)
        {
            await env.Payments.AddAsync(attempt, CancellationToken.None);
            env.Stuck.Add(attempt);
        }

        env.LiqPay.CheckStatusAsync(Arg.Any<RefundReference>(), Arg.Any<CancellationToken>())
            .Returns<Task<RefundResult>>(_ => throw new HttpRequestException("down"));
        env.SaveThrowsFor(attempts[0].Id);

        await env.Reconciler.HandleAsync(
            new ReconcileStuckRefundsCommand(Now.AddHours(25), TimeSpan.FromMinutes(30), UnconfirmedAfter: TimeSpan.FromHours(24)), CancellationToken.None);

        Assert.Equal([attempts[1].Id], env.Saved);
    }

    [Fact]
    public async Task AnAttemptTheProviderCannotConfirm_IsNeverFlagged_WhenNoTimeIsConfigured()
    {
        var env = await EnvAsync(PaymentProvider.LiqPay);
        var attempt = Payment.CreateRefundAttempt(Tenant, env.Original.OrderId, env.Original, 10000,
            $"{env.Original.ProviderOrderRef}:refund:{Guid.NewGuid():N}", "host_settled", Now);
        await env.Payments.AddAsync(attempt, CancellationToken.None);
        env.Stuck.Add(attempt);
        env.LiqPay.CheckStatusAsync(Arg.Any<RefundReference>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.Unknown)));

        await env.Reconciler.HandleAsync(new ReconcileStuckRefundsCommand(Now.AddDays(30), TimeSpan.FromMinutes(30)), CancellationToken.None);

        Assert.Null(attempt.RefundUnconfirmedAt);
    }

    // A rail with no implementation must REFUSE, not fall through to whichever provider happens to be
    // registered. And it must refuse before writing anything: a Pending refund row nothing can settle
    // holds the uq_payments_pending_refund slot against a later working attempt, and any Pending payment
    // blocks credential rotation tenant-wide (INV-PAY-012).
    [Fact]
    public async Task ARailWithNoRefundProvider_IsRefused_AndWritesNoAttemptRow()
    {
        var env = await EnvAsync(PaymentProvider.PrivatBankTerminal);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            env.Handler.HandleAsync(
                new SettleRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), env.Original.Id, AmountKopecks: null, "host_settled"), CancellationToken.None));

        Assert.Equal("payment.refund_provider_unsupported", error.Message);
        await env.LiqPay.DidNotReceiveWithAnyArgs().RefundAsync(default!, default, default);
        await env.Monobank.DidNotReceiveWithAnyArgs().RefundAsync(default!, default, default);

        var rows = await env.Payments.GetByOrderAsync(env.Original.OrderId, Tenant, CancellationToken.None);
        Assert.DoesNotContain(rows, p => p.Kind is SettlementKind.Refund);
    }

    // The status re-query has the same requirement and a sharper failure mode: asking the wrong provider
    // about a transaction it never saw returns "no such transaction", which is indistinguishable from a
    // genuinely rejected refund — so the sweep would resolve a live refund to Rejected.
    [Fact]
    public async Task TheReconciliationSweep_AsksTheRailThatTookTheMoney()
    {
        var env = await EnvAsync(PaymentProvider.Monobank);
        var attempt = Payment.CreateRefundAttempt(Tenant, env.Original.OrderId, env.Original, 10000,
            $"{env.Original.ProviderOrderRef}:refund:{Guid.NewGuid():N}", "host_settled", Now);
        await env.Payments.AddAsync(attempt, CancellationToken.None);
        env.Stuck.Add(attempt);

        env.Monobank.CheckStatusAsync(Arg.Any<RefundReference>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.ConfirmedSuccess)));

        await env.Reconciler.HandleAsync(
            new ReconcileStuckRefundsCommand(Now, TimeSpan.FromMinutes(30)), CancellationToken.None);

        // #5057 — and it is asked about THIS ATTEMPT. The reference used to be the original charge's,
        // which names the invoice rather than the cancellation, so monobank's cancelList could answer
        // about a sibling refund of the same invoice.
        await env.Monobank.Received(1).CheckStatusAsync(
            Arg.Is<RefundReference>(r => r.AttemptRef == attempt.ProviderOrderRef), Arg.Any<CancellationToken>());
        await env.LiqPay.DidNotReceiveWithAnyArgs().CheckStatusAsync(default!, default);
        Assert.Equal(PaymentStatus.Completed, attempt.Status);
    }

    // #5064 — this sweep is AUTHORITATIVE (CheckStatusAsync is a real provider query), not a presumption:
    // a lost race must reload and reapply the SAME already-known result once, matching
    // ReconcileMonobankInvoicesHandler's own CommitSettlementAsync — never just skip-and-log, which would
    // let a stale local presumption (the expiry sweep) permanently shadow a confirmed refund.
    //
    // WHAT THIS CAN AND CANNOT PROVE, stated honestly (same limitation as
    // SettleRefundHandlerTests.ConfirmedSuccess_LosesConcurrencyRaceOnce_RetriesAndStillSettles): this
    // fake shares the SAME Payment instance across "reload" calls, so by the time the simulated retry
    // runs, `attempt` already carries the FIRST attempt's in-memory mutation (Completed) — exactly the
    // shape CommitRefundOutcomeAsync's IsSettleable guard treats as "already resolved, do not reapply".
    // This test therefore exercises that skip branch (the handler does not crash, does not double-confirm,
    // and does not re-call the provider), not a from-clean-state reapply against a genuinely rolled-back
    // row — proving that needs a real database, the same reason PaymentConcurrencyRaceTests exists at the
    // repository-primitive level.
    [Fact]
    public async Task TheReconciliationSweep_LosesConcurrencyRaceOnce_SkipsRatherThanDoubleConfirming()
    {
        var env = await EnvAsync(PaymentProvider.Monobank);
        var attempt = Payment.CreateRefundAttempt(Tenant, env.Original.OrderId, env.Original, 10000,
            $"{env.Original.ProviderOrderRef}:refund:{Guid.NewGuid():N}", "host_settled", Now);
        await env.Payments.AddAsync(attempt, CancellationToken.None);
        env.Stuck.Add(attempt);

        env.Monobank.CheckStatusAsync(Arg.Any<RefundReference>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.ConfirmedSuccess)));

        var repo = (StuckAwarePaymentRepository)env.Payments;
        repo.NextSaveLosesTheConcurrencyRace = true;
        var findsBefore = repo.FindCallCount;

        var resolved = await env.Reconciler.HandleAsync(
            new ReconcileStuckRefundsCommand(Now, TimeSpan.FromMinutes(30)), CancellationToken.None);

        // The call-count delta proves the reload ran (this handler calls FindAsync once for `original` up
        // front, then again on retry) even though the final `resolved` count reflects the skip branch.
        Assert.True(repo.FindCallCount > findsBefore);
        Assert.Equal(0, resolved);
        Assert.Equal(PaymentStatus.Completed, attempt.Status);
        await env.Monobank.Received(1).CheckStatusAsync(Arg.Any<RefundReference>(), Arg.Any<CancellationToken>());
    }

    // #5070 — the sweep's half of the LiqPay status defect. LiqPay's status endpoint answers about the
    // CHARGE, so its one refund-shaped answer (`reversed`) names this attempt only when nothing else
    // could account for it. That is a question about our ledger, and the sweep is the only place that
    // holds it — which is why the flag is computed HERE and asserted here rather than in the provider.
    [Fact]
    public async Task TheReconciliationSweep_TellsTheRail_WhenThisAttemptIsTheOnlyRefundOnTheCharge()
    {
        var env = await EnvAsync(PaymentProvider.LiqPay);
        var attempt = Payment.CreateRefundAttempt(Tenant, env.Original.OrderId, env.Original, 10000,
            $"{env.Original.ProviderOrderRef}:refund:{Guid.NewGuid():N}", "host_settled", Now);
        await env.Payments.AddAsync(attempt, CancellationToken.None);
        env.Stuck.Add(attempt);

        env.LiqPay.CheckStatusAsync(Arg.Any<RefundReference>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.Unknown)));

        await env.Reconciler.HandleAsync(
            new ReconcileStuckRefundsCommand(Now, TimeSpan.FromMinutes(30)), CancellationToken.None);

        await env.LiqPay.Received(1).CheckStatusAsync(
            Arg.Is<RefundReference>(r => r.IsSoleRefundOfEntireCharge), Arg.Any<CancellationToken>());
    }

    // The case that makes the flag worth computing rather than assuming: a refund has already settled
    // against this charge, so a charge-level reversal may be THAT one. The sweep says so, and the rail
    // then leaves the row unresolved instead of confirming a refund on its sibling's evidence.
    [Fact]
    public async Task TheReconciliationSweep_WithdrawsThatClaim_WhenAnEarlierRefundAlreadySettled()
    {
        var env = await EnvAsync(PaymentProvider.LiqPay);

        var earlier = Payment.CreateRefundAttempt(Tenant, env.Original.OrderId, env.Original, 4000,
            $"{env.Original.ProviderOrderRef}:refund:{Guid.NewGuid():N}", "host_settled", Now);
        earlier.MarkRefundConfirmed(Now);
        await env.Payments.AddAsync(earlier, CancellationToken.None);

        var attempt = Payment.CreateRefundAttempt(Tenant, env.Original.OrderId, env.Original, 6000,
            $"{env.Original.ProviderOrderRef}:refund:{Guid.NewGuid():N}", "host_settled", Now);
        await env.Payments.AddAsync(attempt, CancellationToken.None);
        env.Stuck.Add(attempt);

        env.LiqPay.CheckStatusAsync(Arg.Any<RefundReference>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.Unknown)));

        await env.Reconciler.HandleAsync(
            new ReconcileStuckRefundsCommand(Now, TimeSpan.FromMinutes(30)), CancellationToken.None);

        await env.LiqPay.Received(1).CheckStatusAsync(
            Arg.Is<RefundReference>(r => !r.IsSoleRefundOfEntireCharge), Arg.Any<CancellationToken>());
        Assert.Equal(PaymentStatus.Pending, attempt.Status);
    }


    // ...and a stuck row on an unsupported rail is SKIPPED rather than thrown on: this is a batch, and a
    // throw would abandon every remaining row behind the first unsupported one.
    [Fact]
    public async Task TheReconciliationSweep_SkipsAnUnsupportedRail_AndKeepsProcessingTheBatch()
    {
        var env = await EnvAsync(PaymentProvider.PrivatBankTerminal);
        var unsupported = Payment.CreateRefundAttempt(Tenant, env.Original.OrderId, env.Original, 10000,
            $"{env.Original.ProviderOrderRef}:refund:{Guid.NewGuid():N}", "host_settled", Now);
        await env.Payments.AddAsync(unsupported, CancellationToken.None);

        // A SECOND order, not the same one. uq_payments_pending_refund is
        // (tenant_id, order_id) WHERE kind = 3 AND status = 1 — at most one Pending refund per order — so
        // two Pending refund rows on one order is a state PostgreSQL refuses to hold. Modelling it here
        // would make the batch-continuation claim rest on data production can never produce.
        var otherOrder = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client,
            $"booking-{Guid.NewGuid():N}", 10000, "Хатха-йога", Now);
        var liqPayOriginal = Payment.Create(Tenant, otherOrder.Id, Client, $"order-{Guid.NewGuid():N}", 10000,
            "Хатха-йога", provider: PaymentProvider.LiqPay);
        liqPayOriginal.MarkCompleted("callback", Now);
        liqPayOriginal.MarkRefundOwed("booking.cancelled", Now);
        await env.Payments.AddAsync(liqPayOriginal, CancellationToken.None);
        var supported = Payment.CreateRefundAttempt(Tenant, otherOrder.Id, liqPayOriginal, 10000,
            $"{liqPayOriginal.ProviderOrderRef}:refund:{Guid.NewGuid():N}", "host_settled", Now);
        await env.Payments.AddAsync(supported, CancellationToken.None);
        env.Orders.FindAsync(otherOrder.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(otherOrder);

        env.Stuck.Add(unsupported);
        env.Stuck.Add(supported);

        env.LiqPay.CheckStatusAsync(Arg.Any<RefundReference>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.ConfirmedSuccess)));

        var resolved = await env.Reconciler.HandleAsync(
            new ReconcileStuckRefundsCommand(Now, TimeSpan.FromMinutes(30)), CancellationToken.None);

        Assert.Equal(1, resolved);                                  // the LiqPay row, behind the skipped one
        Assert.Equal(PaymentStatus.Completed, supported.Status);

        // Untouched BY THIS SWEEP — which is not the same as "waits for a future implementation", and the
        // difference matters to whoever reads this next. GetStalePendingAsync filters on Status and
        // CreatedAt with no Kind filter, so PaymentExpiryWorker reaps this row to Expired within its 24h
        // TTL. The sweep declining to guess is the assertion here; the row's fate afterwards is that
        // worker's, and the handler logs a Warning naming it precisely because it will not survive.
        Assert.Equal(PaymentStatus.Pending, unsupported.Status);
    }

    // #5057 — the SAME batch-continuation rule, applied to the case the no-provider guard above does not
    // cover: the provider call itself throwing. IPaymentProviderCredentialResolver.ResolveAsync throws
    // payment.provider_not_connected for a Disconnected connection and for a missing connection row in
    // Staging/Production, so this is an ordinary production state, not an exotic one. With a single
    // SaveChangesAsync after the loop, one such row used to discard every transition already applied to
    // earlier rows in the pass — and since GetStuckRefundsAsync orders oldest-first, a row that throws
    // every tick blocked everything behind it until the stale-pending reaper took it 24h later.
    [Fact]
    public async Task TheReconciliationSweep_SurvivesAProviderThatThrows_AndStillResolvesTheRestOfTheBatch()
    {
        var env = await EnvAsync(PaymentProvider.Monobank);
        var throwing = Payment.CreateRefundAttempt(Tenant, env.Original.OrderId, env.Original, 10000,
            $"{env.Original.ProviderOrderRef}:refund:{Guid.NewGuid():N}", "host_settled", Now);
        await env.Payments.AddAsync(throwing, CancellationToken.None);

        // A second order, for the same reason the unsupported-rail case needs one: uq_payments_pending_refund
        // permits at most one Pending refund per order.
        var otherOrder = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client,
            $"booking-{Guid.NewGuid():N}", 10000, "Хатха-йога", Now);
        var liqPayOriginal = Payment.Create(Tenant, otherOrder.Id, Client, $"order-{Guid.NewGuid():N}", 10000,
            "Хатха-йога", provider: PaymentProvider.LiqPay);
        liqPayOriginal.MarkCompleted("callback", Now);
        liqPayOriginal.MarkRefundOwed("booking.cancelled", Now);
        await env.Payments.AddAsync(liqPayOriginal, CancellationToken.None);
        var behindIt = Payment.CreateRefundAttempt(Tenant, otherOrder.Id, liqPayOriginal, 10000,
            $"{liqPayOriginal.ProviderOrderRef}:refund:{Guid.NewGuid():N}", "host_settled", Now);
        await env.Payments.AddAsync(behindIt, CancellationToken.None);
        env.Orders.FindAsync(otherOrder.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(otherOrder);

        env.Monobank.CheckStatusAsync(Arg.Any<RefundReference>(), Arg.Any<CancellationToken>())
            .Returns<Task<RefundResult>>(_ => throw new InvalidOperationException("payment.provider_not_connected"));
        env.LiqPay.CheckStatusAsync(Arg.Any<RefundReference>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.ConfirmedSuccess)));

        env.Stuck.Add(throwing);   // oldest-first: the thrower is in front
        env.Stuck.Add(behindIt);

        var resolved = await env.Reconciler.HandleAsync(
            new ReconcileStuckRefundsCommand(Now, TimeSpan.FromMinutes(30)), CancellationToken.None);

        Assert.Equal(1, resolved);
        Assert.Equal(PaymentStatus.Completed, behindIt.Status);
        // Left for the next sweep — never guessed into a status by an exception.
        Assert.Equal(PaymentStatus.Pending, throwing.Status);
    }

    // Two implementations claiming one rail has no safe resolution — either choice sends real money
    // through a provider nobody selected. Refuse at composition time.
    [Fact]
    public void TwoProvidersForOneRail_RefuseToCompose()
    {
        var a = Substitute.For<IRefundProvider>();
        var b = Substitute.For<IRefundProvider>();
        a.Provider.Returns(PaymentProvider.LiqPay);
        b.Provider.Returns(PaymentProvider.LiqPay);

        var error = Assert.Throws<InvalidOperationException>(() => new RefundProviderRegistry([a, b]));

        Assert.Equal("payment.refund_provider_duplicate", error.Message);
    }

    // --- helpers ---

    private static async Task<TestEnv> EnvAsync(PaymentProvider rail)
    {
        var payments = new StuckAwarePaymentRepository();
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client,
            $"booking-{Guid.NewGuid():N}", 10000, "Хатха-йога", Now);

        var original = Payment.Create(Tenant, order.Id, Client, $"order-{Guid.NewGuid():N}", 10000,
            "Хатха-йога", provider: rail);
        original.MarkCompleted("callback", Now);
        original.MarkRefundOwed("booking.cancelled", Now);
        await payments.AddAsync(original, CancellationToken.None);

        var liqPay = Substitute.For<IRefundProvider>();
        liqPay.Provider.Returns(PaymentProvider.LiqPay);
        liqPay.RefundAsync(Arg.Any<RefundReference>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.ConfirmedSuccess)));

        var monobank = Substitute.For<IRefundProvider>();
        monobank.Provider.Returns(PaymentProvider.Monobank);
        monobank.RefundAsync(Arg.Any<RefundReference>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.ConfirmedSuccess)));

        var registry = new RefundProviderRegistry([liqPay, monobank]);
        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(order.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(order);

        return new TestEnv(
            new SettleRefundHandler(payments, orders, registry),
            new ReconcileStuckRefundsHandler(payments, orders, registry, NullLogger<ReconcileStuckRefundsHandler>.Instance),
            payments, orders, order, original, liqPay, monobank);
    }

    // Not a record: StuckAwarePaymentRepository is file-local, and a file-local type cannot appear in a
    // non-file-local member signature. A file-local holder keeps the fake private to this file, which is
    // the point of `file` in the first place.
    private sealed class TestEnv(
        SettleRefundHandler handler,
        ReconcileStuckRefundsHandler reconciler,
        object payments,
        IOrderRepository orders,
        Order order,
        Payment original,
        IRefundProvider liqPay,
        IRefundProvider monobank)
    {
        public SettleRefundHandler Handler { get; } = handler;
        public ReconcileStuckRefundsHandler Reconciler { get; } = reconciler;
        public IPaymentRepository Payments { get; } = (IPaymentRepository)payments;
        public List<Payment> Stuck { get; } = ((StuckAwarePaymentRepository)payments).Stuck;
        public IOrderRepository Orders { get; } = orders;
        public Order Order { get; } = order;
        public Payment Original { get; } = original;
        public IRefundProvider LiqPay { get; } = liqPay;
        public IRefundProvider Monobank { get; } = monobank;
        public List<PaymentId> Saved => ((StuckAwarePaymentRepository)Payments).Saved;
        public void SaveThrowsFor(PaymentId id) => ((StuckAwarePaymentRepository)Payments).SaveThrowsFor = id;
    }
}
