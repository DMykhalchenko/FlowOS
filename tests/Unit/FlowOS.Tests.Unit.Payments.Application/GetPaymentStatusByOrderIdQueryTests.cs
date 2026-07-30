using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

file sealed class SeedablePaymentRepository : IPaymentRepository
{
    private readonly List<Payment> _store = [];

    public void Seed(Payment payment) => _store.Add(payment);

    public Task<Payment?> FindByOrderIdAsync(TenantId tenantId, string orderId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.TenantId == tenantId && p.OrderId == orderId));

    public Task<Payment?> FindAsync(PaymentId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.Id == id && p.TenantId == tenantId));
    public Task<Payment?> FindByMonobankInvoiceIdAsync(MonobankInvoiceId invoiceId, CancellationToken ct)
        => Task.FromResult<Payment?>(null);
    public Task<IReadOnlyList<Payment>> GetByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetByTenantAsync(TenantId tenantId, PaymentStatus? status, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<int> CountByTenantAsync(TenantId tenantId, PaymentStatus? status, CancellationToken ct)
        => Task.FromResult(0);
    public Task<IReadOnlyList<Payment>> GetStalePendingAsync(DateTimeOffset createdBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task AddAsync(Payment p, CancellationToken ct) { _store.Add(p); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

// #2982 — the read behind the return-from-hosted-checkout surface. It exists because that redirect
// proves nothing: the payer's browser performs it whether they paid, abandoned, or pressed back, and
// the settling callback arrives separately server-to-server. So the surface must ASK, and this query
// must be able to answer every state honestly — including "there is no payment at all".
public sealed class GetPaymentStatusByOrderIdQueryTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly TenantId OtherTenant = new(Guid.NewGuid());

    private static Payment Booking(string orderId, long amountKopecks = 30000)
        => Payment.Create(Tenant, new PaymentClientId(Guid.NewGuid()), orderId, amountKopecks, "Хатха-йога");

    [Fact]
    public async Task ReturnsPending_WhileTheCallbackHasNotLandedYet()
    {
        var repo = new SeedablePaymentRepository();
        var handler = new GetPaymentStatusByOrderIdQueryHandler(repo);
        repo.Seed(Booking("booking-abc"));

        var view = await handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(Tenant, "booking-abc"), CancellationToken.None);

        // Pending is the NORMAL state for a payer who has just been redirected home — the surface must
        // be able to distinguish it from failure, so it must arrive here as Pending and nothing else.
        Assert.Equal(PaymentStatus.Pending, view.Status);
        Assert.Equal(30000, view.AmountKopecks);
        Assert.Null(view.FailureCode);
    }

    [Fact]
    public async Task ReturnsCompleted_OnceSettled()
    {
        var repo = new SeedablePaymentRepository();
        var handler = new GetPaymentStatusByOrderIdQueryHandler(repo);
        var payment = Booking("booking-abc");
        payment.MarkCompleted("{}", DateTimeOffset.UtcNow);
        repo.Seed(payment);

        var view = await handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(Tenant, "booking-abc"), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, view.Status);
    }

    [Fact]
    public async Task ReturnsFailed_WithItsCode()
    {
        var repo = new SeedablePaymentRepository();
        var handler = new GetPaymentStatusByOrderIdQueryHandler(repo);
        var payment = Booking("booking-abc");
        payment.MarkFailed("card_declined", "{}", DateTimeOffset.UtcNow);
        repo.Seed(payment);

        var view = await handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(Tenant, "booking-abc"), CancellationToken.None);

        Assert.Equal(PaymentStatus.Failed, view.Status);
        Assert.Equal("card_declined", view.FailureCode);
    }

    // A checkout the payer abandoned before the provider created anything. This must NOT be reported as
    // Pending: "we are waiting on your bank" and "nothing was ever charged" are different things to be
    // told, and collapsing them would make the surface lie in the one case where the student still owes
    // the studio money.
    [Fact]
    public async Task ReturnsNullStatus_WhenNoPaymentExistsForTheOrder()
    {
        var handler = new GetPaymentStatusByOrderIdQueryHandler(new SeedablePaymentRepository());

        var view = await handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(Tenant, "booking-never-charged"), CancellationToken.None);

        Assert.Null(view.Status);
    }

    // Tenant isolation: order ids are per-studio strings, so the same one can legitimately exist in two
    // studios. Answering across the boundary would leak one studio's payment state into another's page.
    [Fact]
    public async Task DoesNotAnswerAcrossTenants()
    {
        var repo = new SeedablePaymentRepository();
        var handler = new GetPaymentStatusByOrderIdQueryHandler(repo);
        repo.Seed(Booking("booking-abc"));

        var view = await handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(OtherTenant, "booking-abc"), CancellationToken.None);

        Assert.Null(view.Status);
    }
}
