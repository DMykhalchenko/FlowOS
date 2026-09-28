using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

internal sealed class SeedablePaymentRepository : IPaymentRepository
{
    // #5053 — this fake does not exercise the monobank invoice sweep; an empty span is the honest answer.
    public Task<IReadOnlyList<Payment>> GetStuckMonobankInvoicesAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetStuckTerminalChargesAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    // #6425 — Refund-kind sibling; unused by this fixture's tests.
    public Task<IReadOnlyList<Payment>> GetStuckTerminalRefundsAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);

    private readonly List<Payment> _store = [];

    public void Seed(Payment payment) => _store.Add(payment);

    public Task<Payment?> FindByProviderOrderRefAsync(TenantId tenantId, string providerOrderRef, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.TenantId == tenantId && p.ProviderOrderRef == providerOrderRef));

    public Task<IReadOnlyList<Payment>> GetByOrderAsync(OrderId orderId, TenantId tenantId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(
            _store.Where(p => p.TenantId == tenantId && p.OrderId == orderId).OrderBy(p => p.CreatedAt).ToList());

    public Task<Payment?> FindAsync(PaymentId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.Id == id && p.TenantId == tenantId));
    public Task<Payment?> FindByMonobankInvoiceIdAsync(MonobankInvoiceId invoiceId, CancellationToken ct)
        => Task.FromResult<Payment?>(null);
    // #5084 — answered from the store: this is the «Оплати» cell's real source, so a fake that always
    // returns empty cannot fail a filter test on the query that actually feeds the UI.
    public Task<IReadOnlyList<Payment>> GetByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(
            _store.Where(p => p.TenantId == tenantId && p.CreatedAt >= from && p.CreatedAt <= to)
                  .OrderBy(p => p.CreatedAt).ToList());
    // #6293 — Payment carries no Payee of its own and no test here seeds a payee-scoped fixture, so an
    // empty span is the honest answer, matching GetUnattemptedAsync's own style below.
    public Task<IReadOnlyList<Payment>> GetByPayeeInWindowAsync(ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    // #5084 — answered from the store rather than a flat empty list, for the same reason
    // CountBlockingPendingForPayeeAsync below is: a fake that always says "nothing matches" cannot fail
    // a filter test, so the filter it is supposed to exercise would pass with the filter deleted.
    public Task<IReadOnlyList<Payment>> GetByTenantAsync(TenantId tenantId, PaymentStatus? status, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(
            _store.Where(p => p.TenantId == tenantId && (status is null || p.Status == status))
                  .OrderBy(p => p.CreatedAt).Skip(skip).Take(take).ToList());
    // #5098 — answered from the store, matching GetByTenantAsync's own filter: a fake total that is always
    // 0 cannot fail a test asserting the paged total agrees with the rows GetByTenantAsync returns.
    public Task<int> CountByTenantAsync(TenantId tenantId, PaymentStatus? status, CancellationToken ct)
        => Task.FromResult(_store.Count(p => p.TenantId == tenantId && (status is null || p.Status == status)));
    // #5942 — answered from the store for the same reason every count above is: a fake that always
    // returns 0 cannot fail a filter test, so the predicate it exists to exercise would pass deleted.
    public Task<int> CountUnsettledAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.Count(p => p.TenantId == tenantId
            && (p.Status == PaymentStatus.Pending || p.Status == PaymentStatus.RefundOwed)));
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
    public Task<IReadOnlyList<Payment>> GetLapsedFailuresAsync(DateTimeOffset failedBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store
            .Where(p => p.Status == PaymentStatus.Failed && p.FailureLapsedAt is null
                     && p.FailedAt is not null && p.FailedAt < failedBefore)
            .OrderBy(p => p.FailedAt).Take(take).ToList());
    public Task<IReadOnlyList<Payment>> GetStuckRefundsAsync(DateTimeOffset createdBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    // #6093 — answered from the store, matching every other filter above: a fake that always returns
    // empty cannot fail the merge handler's own repointing test.
    public Task<IReadOnlyList<Payment>> GetByClientAsync(PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store.Where(p => p.ClientId == clientId).ToList());
    public Task AddAsync(Payment p, CancellationToken ct) { _store.Add(p); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

    // #4612 — the fake commits for real, so it answers true. The FALSE path (the order-id index
    // refusing a concurrent duplicate) is a PostgreSQL fact and is proved against a real database,
    // not here; a fake that could return false on demand would only ever prove the handler reads
    // the bool it was handed.
    public Task<bool> TrySaveChangesAsync(Payment payment, CancellationToken ct) => Task.FromResult(true);
    public Task<bool> TrySaveConcurrentlyAsync(Payment payment, CancellationToken ct) => Task.FromResult(true);
    public Task<bool> TrySaveConcurrentlyAsync(IReadOnlyCollection<Payment> payments, CancellationToken ct) => Task.FromResult(true);
}

internal sealed class SeedableOrderRepository : IOrderRepository
{
    private readonly List<Order> _store = [];
    private readonly List<Payment> _settlements = [];

    public void Seed(Order order) => _store.Add(order);

    // #5952 — the settlements an order's balance is derived from. Seeded separately because a Payment is
    // its own aggregate; the fake joins them the way the database does.
    public void SeedSettlement(Payment payment) => _settlements.Add(payment);

    // Answered from the store, through the AGGREGATE's own arithmetic rather than a second copy of it:
    // this fake exists to exercise the handler's composition, so the rule it measures against must be the
    // real one. (Whether the SQL restatement in OrderRepository agrees with this is a different claim,
    // and only a database can settle it — OrderBalanceCountsIntegrationTests does.)
    public Task<OrderBalanceCounts> CountOutstandingAsync(TenantId tenantId, CancellationToken ct)
    {
        var balances = _store
            .Where(o => o.TenantId == tenantId && !o.IsVoided)
            .Select(o => new
            {
                Outstanding = o.OutstandingKopecks(
                    _settlements.Where(p => p.TenantId == tenantId && p.OrderId == o.Id).Select(SettlementLine.From)),
                InFlight = _settlements.Any(p => p.TenantId == tenantId && p.OrderId == o.Id
                    && p.Status == PaymentStatus.Pending
                    && p.Kind is SettlementKind.Charge or SettlementKind.Cash
                              or SettlementKind.Comp or SettlementKind.WriteOff),
            })
            .ToList();

        return Task.FromResult(new OrderBalanceCounts(
            balances.Count(b => b.Outstanding > 0 && !b.InFlight),
            balances.Count(b => b.Outstanding < 0)));
    }

    public Task<Order?> FindAsync(OrderId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(o => o.Id == id && o.TenantId == tenantId));
    public Task<Order?> FindBySubjectRefAsync(TenantId tenantId, string subjectRef, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(o => o.TenantId == tenantId && o.SubjectRefs.Contains(subjectRef)));
    public Task<IReadOnlyList<Order>> GetByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    => Task.FromResult<IReadOnlyList<Order>>([]);

    public Task<IReadOnlyList<Order>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Order>>(_store.Where(o => o.TenantId == tenantId).ToList());

    public Task<IReadOnlyList<Order>> GetUnattemptedAsync(
        DateTimeOffset createdBefore, IReadOnlyList<string> subjectPrefixes, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>([]);

    // #6093 — answered from the store, matching GetByTenantAsync's own style: a fake that always
    // returns empty cannot fail the merge handler's own repointing test.
    public Task<IReadOnlyList<Order>> GetByClientAsync(PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>(_store.Where(o => o.ClientId == clientId).ToList());

    public Task<IReadOnlyList<Order>> GetByPayeeInWindowAsync(ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>(_store.Where(o => o.Payee == payee && o.CreatedAt >= from && o.CreatedAt <= to).ToList());
    public Task<IReadOnlyList<Order>> GetByPayeeAsync(ConnectionOwner payee, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>(_store.Where(o => o.Payee == payee).ToList());

    public Task AddAsync(Order order, CancellationToken ct) { _store.Add(order); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

internal sealed record StatusLedgerFixture(SeedablePaymentRepository Payments, SeedableOrderRepository Orders, Order Order)
{
    public GetPaymentStatusByOrderIdQueryHandler Handler => new(Payments, Orders);
}

// #2982 — the read behind the return-from-hosted-checkout surface. It exists because that redirect
// proves nothing: the payer's browser performs it whether they paid, abandoned, or pressed back, and
// the settling callback arrives separately server-to-server. So the surface must ASK, and this query
// must be able to answer every state honestly — including "there is no payment at all".
//
// ADR-0017 — the address it is asked by is the order's SUBJECT reference ("booking-<guid>"), and what it
// reads is that order's settlement ledger.
public sealed class GetPaymentStatusByOrderIdQueryTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly TenantId OtherTenant = new(Guid.NewGuid());

    // An order for one booking, seeded the way the checkout handler writes it: the order first, the
    // settlement row against it.
    private static StatusLedgerFixture Booking(string subjectRef, long amountKopecks = 30000, bool withSettlement = true)
    {
        var payments = new SeedablePaymentRepository();
        var orders = new SeedableOrderRepository();
        var clientId = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), clientId, subjectRef, amountKopecks, "Хатха-йога", DateTimeOffset.UtcNow);
        orders.Seed(order);

        if (withSettlement)
            payments.Seed(Payment.Create(Tenant, order.Id, clientId, subjectRef, amountKopecks, "Хатха-йога"));

        return new StatusLedgerFixture(payments, orders, order);
    }

    private static Payment Settlement(StatusLedgerFixture fixture, long amountKopecks, string providerOrderRef)
    {
        var payment = Payment.Create(Tenant, fixture.Order.Id, fixture.Order.ClientId, providerOrderRef, amountKopecks, "Хатха-йога");
        fixture.Payments.Seed(payment);
        return payment;
    }

    [Fact]
    public async Task ReturnsPending_WhileTheCallbackHasNotLandedYet()
    {
        var fixture = Booking("booking-abc");

        var view = await fixture.Handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(Tenant, "booking-abc"), CancellationToken.None);

        // Pending is the NORMAL state for a payer who has just been redirected home — the surface must
        // be able to distinguish it from failure, so it must arrive here as Pending and nothing else.
        Assert.Equal(PaymentStatus.Pending, view.Status);
        Assert.Equal(30000, view.AmountKopecks);
        Assert.Null(view.FailureCode);
    }

    [Fact]
    public async Task CarriesTheOrdersAmountDue_EvenOnceSettled()
    {
        var fixture = Booking("booking-abc", withSettlement: false);
        Settlement(fixture, 30000, "booking-abc").MarkCompleted("{}", DateTimeOffset.UtcNow);

        var view = await fixture.Handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(Tenant, "booking-abc"), CancellationToken.None);

        Assert.Equal(fixture.Order.AmountDueKopecks, view.OrderAmountDueKopecks);
    }

    [Fact]
    public async Task ReturnsCompleted_OnceSettled()
    {
        var fixture = Booking("booking-abc", withSettlement: false);
        Settlement(fixture, 30000, "booking-abc").MarkCompleted("{}", DateTimeOffset.UtcNow);

        var view = await fixture.Handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(Tenant, "booking-abc"), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, view.Status);
    }

    [Fact]
    public async Task ReturnsFailed_WithItsCode()
    {
        var fixture = Booking("booking-abc", withSettlement: false);
        Settlement(fixture, 30000, "booking-abc").MarkFailed("card_declined", "{}", DateTimeOffset.UtcNow);

        var view = await fixture.Handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(Tenant, "booking-abc"), CancellationToken.None);

        Assert.Equal(PaymentStatus.Failed, view.Status);
        Assert.Equal("card_declined", view.FailureCode);
    }

    // ADR-0017 — the case the ledger exists for. A second attempt opened after the first one settled must
    // not make the order read as unpaid again: a caller asking "did this go through?" is asking about the
    // money, and the money went through. Under the old one-row shape this state could not be represented
    // at all, which is why a reschedule had to invent a second row under a second order id.
    [Fact]
    public async Task ReturnsSettled_WhenALaterAttemptIsStillPending()
    {
        var fixture = Booking("booking-abc", withSettlement: false);
        Settlement(fixture, 30000, "booking-abc").MarkCompleted("{}", DateTimeOffset.UtcNow);
        Settlement(fixture, 30000, "booking-abc-retry");

        var view = await fixture.Handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(Tenant, "booking-abc"), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, view.Status);
    }

    // A checkout the payer abandoned before the provider created anything. This must NOT be reported as
    // Pending: "we are waiting on your bank" and "nothing was ever charged" are different things to be
    // told, and collapsing them would make the surface lie in the one case where the student still owes
    // the studio money.
    [Fact]
    public async Task ReturnsNullStatus_WhenNoPaymentExistsForTheOrder()
    {
        var handler = new GetPaymentStatusByOrderIdQueryHandler(new SeedablePaymentRepository(), new SeedableOrderRepository());

        var view = await handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(Tenant, "booking-never-charged"), CancellationToken.None);

        Assert.Null(view.Status);
    }

    // An order that exists with nothing settled against it — what a host-added participant looks like
    // before anyone has recorded how they paid (#3416). Still "nothing settled", but the amount owed is
    // knowable and is stated.
    [Fact]
    public async Task ReturnsNullStatusWithTheAmountDue_WhenTheOrderHasNoSettlementYet()
    {
        var fixture = Booking("booking-added-by-host", amountKopecks: 25000, withSettlement: false);

        var view = await fixture.Handler.HandleAsync(
            new GetPaymentStatusByOrderIdQuery(Tenant, "booking-added-by-host"), CancellationToken.None);

        Assert.Null(view.Status);
        Assert.Equal(25000, view.AmountKopecks);
    }

    // Tenant isolation: order ids are per-studio strings, so the same one can legitimately exist in two
    // studios. Answering across the boundary would leak one studio's payment state into another's page.
    [Fact]
    public async Task DoesNotAnswerAcrossTenants()
    {
        var fixture = Booking("booking-abc");

        var view = await fixture.Handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(OtherTenant, "booking-abc"), CancellationToken.None);

        Assert.Null(view.Status);
    }

    // #3443 — the two fields a pay-key decision is allowed to rest on. They are asked separately because a
    // rescheduled booking answers them in OPPOSITE directions, which is the whole reason "is there a row
    // under my key?" was the wrong question.

    [Fact]
    public async Task NoOrder_ReportsUnknownOutstanding_NotZero()
    {
        // Null must not read as "nothing owed": a booking that never reached checkout owes its full price,
        // and only the caller knows what that is. Reporting 0 here would withhold the pay key from every
        // unpaid booking in the product.
        var handler = new GetPaymentStatusByOrderIdQueryHandler(new SeedablePaymentRepository(), new SeedableOrderRepository());

        var view = await handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(Tenant, "booking-never-charged"), CancellationToken.None);

        Assert.Null(view.OutstandingKopecks);
        Assert.False(view.HasAttemptUnderThisRef);
    }

    [Fact]
    public async Task SettledOrder_ReportsNothingOutstanding()
    {
        var fixture = Booking("booking-abc", amountKopecks: 30000, withSettlement: false);
        Settlement(fixture, 30000, "booking-abc").MarkCompleted("{}", DateTimeOffset.UtcNow);

        var view = await fixture.Handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(Tenant, "booking-abc"), CancellationToken.None);

        Assert.Equal(0, view.OutstandingKopecks);
        Assert.True(view.HasAttemptUnderThisRef);
    }

    [Fact]
    public async Task PendingAttempt_SettlesNothing_SoTheBalanceStillStands()
    {
        var fixture = Booking("booking-abc", amountKopecks: 30000);

        var view = await fixture.Handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(Tenant, "booking-abc"), CancellationToken.None);

        // An attempt in flight is not a payment. The money is still owed — and the reason the key is
        // nonetheless withheld is the OTHER field, not this one.
        Assert.Equal(30000, view.OutstandingKopecks);
        Assert.True(view.HasAttemptUnderThisRef);
    }

    [Fact]
    public async Task RescheduledOrder_AskedByTheNewBooking_IsSettledAndHasNoAttemptOfItsOwn()
    {
        // The exact post-reschedule shape (#3443): one order, its settled row keyed to the OLD booking,
        // now standing for the new one. Settled ⇒ the pay key is withheld; no attempt under the new key
        // ⇒ it is withheld for the right reason, and a checkout would be free to be created if it weren't.
        var fixture = Booking("booking-old", amountKopecks: 30000, withSettlement: false);
        Settlement(fixture, 30000, "booking-old").MarkCompleted("{}", DateTimeOffset.UtcNow);
        fixture.Order.RepointSubject("booking-new", 30000, "Хатха-йога", DateTimeOffset.UtcNow);

        var view = await fixture.Handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(Tenant, "booking-new"), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, view.Status);
        Assert.Equal(0, view.OutstandingKopecks);
        Assert.False(view.HasAttemptUnderThisRef);
    }

    [Fact]
    public async Task RescheduledUnpaidOrder_AskedByTheNewBooking_StillOwesAndCanBeCharged()
    {
        // The case the repoint would otherwise have broken. The student abandoned checkout on the old
        // booking, then moved the class. The order travels with them carrying a Pending row under the OLD
        // key: the money is still owed, and nothing blocks a fresh checkout under the NEW one. Reading
        // "the order has a row ⇒ withhold" here would leave them unable to pay at all.
        var fixture = Booking("booking-old", amountKopecks: 30000);
        fixture.Order.RepointSubject("booking-new", 30000, "Хатха-йога", DateTimeOffset.UtcNow);

        var view = await fixture.Handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(Tenant, "booking-new"), CancellationToken.None);

        Assert.Equal(30000, view.OutstandingKopecks);
        Assert.False(view.HasAttemptUnderThisRef);
    }
}
