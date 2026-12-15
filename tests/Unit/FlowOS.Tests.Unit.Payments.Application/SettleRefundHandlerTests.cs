using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

file sealed class FakePaymentRepository : IPaymentRepository
{
    public void DiscardUnsaved() => throw new NotSupportedException();

    // #5053 — this fake does not exercise the monobank invoice sweep; an empty span is the honest answer.
    public Task<IReadOnlyList<Payment>> GetStuckMonobankInvoicesAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetStuckTerminalChargesAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    // #6425 — Refund-kind sibling; unused by this fixture's tests.
    public Task<IReadOnlyList<Payment>> GetStuckTerminalRefundsAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);

    private readonly List<Payment> _store = [];

    // #5064 — see the identical comment on the sibling fake in PaymentApplicationTests.cs: a mutation
    // test proved a final-status-only assertion is vacuous here too, since FindAsync returns the SAME
    // shared instance a first attempt already mutated. The call-count delta is what actually proves a
    // retry's reload ran.
    public int FindCallCount { get; private set; }

    public Task<Payment?> FindAsync(PaymentId id, TenantId tenantId, CancellationToken ct)
    {
        FindCallCount++;
        return Task.FromResult(_store.FirstOrDefault(p => p.Id == id && p.TenantId == tenantId));
    }
    // #12069 — the untracked read a refund makes before the order's lock; not a FindAsync, so it is not counted in FindCallCount.
    public Task<OrderId?> FindOrderIdAsync(PaymentId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.Id == id && p.TenantId == tenantId)?.OrderId);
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
    // #4544 — answered from the store rather than a flat zero: a fake that always says "nothing is in
    // flight" silently disarms the INV-PAY-012 guard for every test that uses it.
    public Task<int> CountBlockingPendingForPayeeAsync(ConnectionOwner payee, PaymentProvider provider, bool credentialProven, CancellationToken ct)
        => Task.FromResult(_store.Count(p => p.Provider == provider && p.Status == PaymentStatus.Pending
           && (credentialProven || p.MonobankInvoiceId is not null || p.PosOperationToken is not null
       || p.Kind == SettlementKind.Refund)));
    public Task<IReadOnlyList<Payment>> GetStalePendingAsync(DateTimeOffset createdBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetReminderCandidatesAsync(DateTimeOffset createdBefore, DateTimeOffset expiredNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetRefundOwedAsync(int skip, int take, CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<Payment>> GetLapsedFailuresAsync(DateTimeOffset failedBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store
            .Where(p => p.Status == PaymentStatus.Failed && p.FailureLapsedAt is null
                     && p.FailedAt is not null && p.FailedAt < failedBefore)
            .OrderBy(p => p.FailedAt).Take(take).ToList());
    public Task<Payment?> FindUnconfirmedRefundOfAsync(TenantId tenantId, PaymentId originalId, CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<Payment>> GetStuckRefundsAsync(DateTimeOffset createdBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store
            .Where(p => p.Kind is SettlementKind.Refund && p.Status is PaymentStatus.Pending && p.CreatedAt < createdBefore)
            .ToList());
    public Task<IReadOnlyList<Payment>> GetByClientAsync(PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store.Where(p => p.ClientId == clientId).ToList());
    public Task AddAsync(Payment p, CancellationToken ct) { _store.Add(p); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

    // #4612 — the fake commits for real, so it answers true. The FALSE path (the order-id index
    // refusing a concurrent duplicate) is a PostgreSQL fact and is proved against a real database,
    // not here; a fake that could return false on demand would only ever prove the handler reads
    // the bool it was handed.
    public Task<bool> TrySaveChangesAsync(Payment payment, CancellationToken ct) => Task.FromResult(true);
    public Task<bool> TrySaveConcurrentlyAsync(Payment payment, CancellationToken ct) => TrySaveConcurrentlyAsync([payment], ct);

    // #5064 — one-shot, like a real race: the SECOND attempt on the same rows is not itself racing anyone.
    public bool NextSaveLosesTheConcurrencyRace { get; set; }

    public Task<bool> TrySaveConcurrentlyAsync(IReadOnlyCollection<Payment> payments, CancellationToken ct)
    {
        if (NextSaveLosesTheConcurrencyRace)
        {
            NextSaveLosesTheConcurrencyRace = false;
            return Task.FromResult(false);
        }

        return Task.FromResult(true);
    }
}

// DEC-069-A (#3419) — SettleRefundHandler is the host-facing entry point that calls the real
// IRefundProvider. These tests use NSubstitute for the provider (a genuine external double, per
// AGENTS.md) and real aggregates/fakes for everything else.
public sealed class SettleRefundHandlerTests
{
    // #4544 — the handler resolves the refund's rail from the order's payee, so every case needs the
    // order readable. A substitute rather than a fake store: what is under test is the refund transition,
    // and the only thing asked of the repository here is "give me this order".
    private static IOrderRepository Orders(Order order)
    {
        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(order.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(order);
        return orders;
    }

    // #5054 — the handler now resolves the refund seam by RAIL. These cases all charge through LiqPay,
    // so the substitute declares that rail and the registry hands it back. Stubbing Provider explicitly
    // rather than leaning on the enum's default: a substitute that answered the default would pass this
    // suite even if the handler asked for a rail nobody charged.
    private static IRefundProviderRegistry Registry(IRefundProvider provider)
    {
        provider.Provider.Returns(PaymentProvider.LiqPay);
        return new RefundProviderRegistry([provider]);
    }

    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task ConfirmedSuccess_MarksAttemptCompleted_AndFlipsOriginalToRefunded_WhenFullyOutstanding()
    {
        var payments = new FakePaymentRepository();
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, $"booking-{Guid.NewGuid():N}", 10000, "Хатха-йога", Now);
        var original = Payment.Create(Tenant, order.Id, Client, $"order-{Guid.NewGuid():N}", 10000, "Хатха-йога",
            provider: PaymentProvider.LiqPay);
        original.MarkCompleted("callback", Now);
        original.MarkRefundOwed("booking.cancelled", Now);
        await payments.AddAsync(original, CancellationToken.None);

        var provider = Substitute.For<IRefundProvider>();
        provider.RefundAsync(
            Arg.Is<RefundReference>(r => r.Payee == ConnectionOwner.Studio(Tenant) && r.ChargeOrderRef == original.ProviderOrderRef),
            10000, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.ConfirmedSuccess)));

        var handler = new SettleRefundHandler(payments, Orders(order), Registry(provider));
        var attempt = await handler.HandleAsync(
            new SettleRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), original.Id, AmountKopecks: null, "host_settled"), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, attempt.Status);
        Assert.Equal(SettlementKind.Refund, attempt.Kind);
        Assert.Equal(original.Id, attempt.RefundOfPaymentId);
        Assert.Equal(PaymentStatus.Refunded, original.Status);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // AUD-PAYM-026 (#9069) — the refund attempt is stamped from the handler's clock, not the wall clock.
    [Fact]
    public async Task TheRefundAttempt_IsStampedFromTheClockTheHandlerIsGiven()
    {
        var at = new DateTimeOffset(2031, 3, 4, 5, 6, 7, TimeSpan.Zero);
        var payments = new FakePaymentRepository();
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, $"booking-{Guid.NewGuid():N}", 10000, "Хатха-йога", Now);
        var original = Payment.Create(Tenant, order.Id, Client, $"order-{Guid.NewGuid():N}", 10000, "Хатха-йога",
            provider: PaymentProvider.LiqPay);
        original.MarkCompleted("callback", Now);
        original.MarkRefundOwed("booking.cancelled", Now);
        await payments.AddAsync(original, CancellationToken.None);

        var provider = Substitute.For<IRefundProvider>();
        provider.RefundAsync(Arg.Any<RefundReference>(), 10000, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.ConfirmedSuccess)));

        var handler = new SettleRefundHandler(payments, Orders(order), Registry(provider), clock: new FixedClock(at));
        var attempt = await handler.HandleAsync(
            new SettleRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), original.Id, AmountKopecks: null, "host_settled"), CancellationToken.None);

        Assert.Equal(at, attempt.CreatedAt);
    }

    // #5064 — the provider's RefundAsync call already happened and moved real money by the time the
    // final save runs; a lost race there must reload BOTH rows (the attempt and the original it reverses)
    // and reapply the SAME already-known result once, never re-decide anything or re-call the provider.
    //
    // WHAT THIS CAN AND CANNOT PROVE, stated honestly after a mutation test found the first version
    // vacuous: this fake shares the SAME Payment instance across "reload" calls (no real rollback), so by
    // the time the simulated retry runs, `attempt` is already the FIRST attempt's in-memory mutation
    // (Completed) — the exact shape SettleRefundHandler's IsSettleable guard treats as "already resolved,
    // skip reapplying" rather than "genuinely reset, reapply". This test therefore exercises that skip
    // branch, not a from-scratch reapply against a truly rolled-back row — proving the handler does not
    // crash on a lost race and does not re-call the provider, which the call-count and provider-call
    // assertions below genuinely establish. Proving the from-clean-state reapply branch needs a real
    // database rollback, the same reason PaymentConcurrencyRaceTests exists for the repository primitive —
    // no equivalent exists yet at the SettleRefundHandler level.
    [Fact]
    public async Task ConfirmedSuccess_LosesConcurrencyRaceOnce_RetriesAndStillSettles()
    {
        var payments = new FakePaymentRepository();
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, $"booking-{Guid.NewGuid():N}", 10000, "Хатха-йога", Now);
        var original = Payment.Create(Tenant, order.Id, Client, $"order-{Guid.NewGuid():N}", 10000, "Хатха-йога",
            provider: PaymentProvider.LiqPay);
        original.MarkCompleted("callback", Now);
        original.MarkRefundOwed("booking.cancelled", Now);
        await payments.AddAsync(original, CancellationToken.None);

        var provider = Substitute.For<IRefundProvider>();
        provider.RefundAsync(
            Arg.Is<RefundReference>(r => r.Payee == ConnectionOwner.Studio(Tenant) && r.ChargeOrderRef == original.ProviderOrderRef),
            10000, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.ConfirmedSuccess)));

        payments.NextSaveLosesTheConcurrencyRace = true;
        var findsBefore = payments.FindCallCount;

        var handler = new SettleRefundHandler(payments, Orders(order), Registry(provider));
        var attempt = await handler.HandleAsync(
            new SettleRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), original.Id, AmountKopecks: null, "host_settled"), CancellationToken.None);

        // #5064 — a mutation test proved the two status assertions alone are vacuous: the fake's FindAsync
        // returns the SAME instances the first attempt already mutated, so they read right even with the
        // whole retry block deleted. The call-count delta is what actually proves the reload ran: this
        // handler calls FindAsync once for `original` up front, then TWICE more on retry (reloadedAttempt
        // + reloadedOriginal) — deleting the retry block drops this from 3 to 1.
        Assert.Equal(3, payments.FindCallCount - findsBefore);

        Assert.Equal(PaymentStatus.Completed, attempt.Status);
        Assert.Equal(PaymentStatus.Refunded, original.Status);
        // The provider is dispatched to EXACTLY once — a retry re-persists the already-known result, it
        // never re-calls the provider (which would risk a duplicate refund attempt at the bank).
        await provider.Received(1).RefundAsync(Arg.Any<RefundReference>(), Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConfirmedRejected_MarksAttemptRefundFailed_AndLeavesOriginalRefundOwed()
    {
        var payments = new FakePaymentRepository();
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, $"booking-{Guid.NewGuid():N}", 10000, "Хатха-йога", Now);
        var original = Payment.Create(Tenant, order.Id, Client, $"order-{Guid.NewGuid():N}", 10000, "Хатха-йога",
            provider: PaymentProvider.LiqPay);
        original.MarkCompleted("callback", Now);
        original.MarkRefundOwed("booking.cancelled", Now);
        await payments.AddAsync(original, CancellationToken.None);

        var provider = Substitute.For<IRefundProvider>();
        provider.RefundAsync(
            Arg.Is<RefundReference>(r => r.Payee == ConnectionOwner.Studio(Tenant) && r.ChargeOrderRef == original.ProviderOrderRef),
            10000, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.ConfirmedRejected, "insufficient_funds")));

        var handler = new SettleRefundHandler(payments, Orders(order), Registry(provider));
        var attempt = await handler.HandleAsync(
            new SettleRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), original.Id, AmountKopecks: null, "host_settled"), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundFailed, attempt.Status);
        Assert.Equal(PaymentStatus.RefundOwed, original.Status);
    }

    [Fact]
    public async Task AmbiguousOutcome_LeavesAttemptPending_AndOriginalRefundOwed()
    {
        // Ruling #6 — never retried inline, never guessed into a status.
        var payments = new FakePaymentRepository();
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, $"booking-{Guid.NewGuid():N}", 10000, "Хатха-йога", Now);
        var original = Payment.Create(Tenant, order.Id, Client, $"order-{Guid.NewGuid():N}", 10000, "Хатха-йога",
            provider: PaymentProvider.LiqPay);
        original.MarkCompleted("callback", Now);
        original.MarkRefundOwed("booking.cancelled", Now);
        await payments.AddAsync(original, CancellationToken.None);

        var provider = Substitute.For<IRefundProvider>();
        provider.RefundAsync(
            Arg.Is<RefundReference>(r => r.Payee == ConnectionOwner.Studio(Tenant) && r.ChargeOrderRef == original.ProviderOrderRef),
            10000, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.Unknown)));

        var handler = new SettleRefundHandler(payments, Orders(order), Registry(provider));
        var attempt = await handler.HandleAsync(
            new SettleRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), original.Id, AmountKopecks: null, "host_settled"), CancellationToken.None);

        Assert.Equal(PaymentStatus.Pending, attempt.Status);
        Assert.Equal(PaymentStatus.RefundOwed, original.Status);
    }

    [Fact]
    public async Task ARefundAlreadyPending_RejectsASecondAttempt()
    {
        // Ruling #4 — the app-layer half of the idempotency guard.
        var payments = new FakePaymentRepository();
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, $"booking-{Guid.NewGuid():N}", 10000, "Хатха-йога", Now);
        var original = Payment.Create(Tenant, order.Id, Client, $"order-{Guid.NewGuid():N}", 10000, "Хатха-йога",
            provider: PaymentProvider.LiqPay);
        original.MarkCompleted("callback", Now);
        original.MarkRefundOwed("booking.cancelled", Now);
        await payments.AddAsync(original, CancellationToken.None);

        var pendingAttempt = Payment.CreateRefundAttempt(Tenant, order.Id, original, 10000, "refund-existing", "prior attempt", Now);
        await payments.AddAsync(pendingAttempt, CancellationToken.None);

        var provider = Substitute.For<IRefundProvider>();
        var handler = new SettleRefundHandler(payments, Orders(order), Registry(provider));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new SettleRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), original.Id, AmountKopecks: null, "host_settled"), CancellationToken.None));
        Assert.Equal("payment.refund_already_pending", error.Message);
    }

    [Fact]
    public async Task OriginalNotRefundOwed_Throws()
    {
        var payments = new FakePaymentRepository();
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, $"booking-{Guid.NewGuid():N}", 10000, "Хатха-йога", Now);
        var original = Payment.Create(Tenant, order.Id, Client, $"order-{Guid.NewGuid():N}", 10000, "Хатха-йога",
            provider: PaymentProvider.LiqPay);
        original.MarkCompleted("callback", Now);
        await payments.AddAsync(original, CancellationToken.None);

        var provider = Substitute.For<IRefundProvider>();
        var handler = new SettleRefundHandler(payments, Orders(order), Registry(provider));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new SettleRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), original.Id, AmountKopecks: null, "host_settled"), CancellationToken.None));
        Assert.Equal("payment.refund_requires_refund_owed", error.Message);
    }
}
