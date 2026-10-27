using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #3417 — Pending must be transient, not absorbing (INV-PAY-016), and expiry must be recoverable.
public sealed class PaymentExpiryTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static Payment Pending() =>
        Payment.Create(Tenant, OrderId.New(), Client, $"order-{Guid.NewGuid():N}", 10000, "Test payment");

    private static Payment Expired()
    {
        var p = Pending();
        p.Expire(Now);
        return p;
    }

    [Fact]
    public void Expire_FromPending_EmitsPaymentExpired()
    {
        var p = Pending();

        p.Expire(Now);

        Assert.Equal(PaymentStatus.Expired, p.Status);
        Assert.Equal(Now, p.ExpiredAt);
        Assert.Single(p.DomainEvents.OfType<PaymentExpired>());
    }

    [Fact]
    public void Expire_IsIdempotentOnRepeat()
    {
        var p = Expired();

        p.Expire(Now.AddHours(1));

        Assert.Equal(PaymentStatus.Expired, p.Status);
        // The first expiry's time stands — a second sweep must not restate when the row lapsed.
        Assert.Equal(Now, p.ExpiredAt);
        Assert.Single(p.DomainEvents.OfType<PaymentExpired>());
    }

    [Fact]
    public void Expire_FromSettledPayment_Throws()
    {
        var p = Pending();
        p.MarkCompleted("callback_data", Now);

        Assert.Equal("payment.invalid_transition", Assert.Throws<InvalidOperationException>(() => p.Expire(Now)).Message);
    }

    // The load-bearing pair: expiry is a presumption the sweep made, and the provider overrules it. Without
    // these, a charge that succeeded at the bank whose callback landed late would be rejected forever and
    // the studio would have taken money FlowOS denies having.
    [Fact]
    public void MarkCompleted_AfterExpiry_SettlesTheRow()
    {
        var p = Expired();

        p.MarkCompleted("callback_data", Now.AddHours(2));

        Assert.Equal(PaymentStatus.Completed, p.Status);
        Assert.Single(p.DomainEvents.OfType<PaymentCompleted>());
    }

    [Fact]
    public void MarkFailed_AfterExpiry_SettlesTheRow()
    {
        var p = Expired();

        p.MarkFailed("payment.provider_failed", "callback_data", Now.AddHours(2));

        Assert.Equal(PaymentStatus.Failed, p.Status);
        Assert.Single(p.DomainEvents.OfType<PaymentFailed>());
    }

    [Fact]
    public void MarkCompletedByMonobank_AfterExpiry_SettlesTheRow()
    {
        var p = Pending();
        p.AttachMonobankInvoice(new MonobankInvoiceId("inv-1"), "https://pay.mbnk.biz/inv-1", Now);
        p.Expire(Now.AddHours(1));

        p.MarkCompletedByMonobank("raw_body", Now.AddHours(2));

        Assert.Equal(PaymentStatus.Completed, p.Status);
        Assert.Single(p.DomainEvents.OfType<MonobankPaymentCompleted>());
    }

    [Fact]
    public void Accept_AfterExpiry_RecordsTheOfflineReceipt()
    {
        var p = Expired();

        p.Accept("cash", Now.AddHours(2));

        Assert.Equal(PaymentStatus.Accepted, p.Status);
        Assert.Single(p.DomainEvents.OfType<PaymentAccepted>());
    }

    // Settling an expired attempt is recovery; STARTING a new charge on it is not. A student who walked
    // away from a checkout must not have it resurrected under them.
    [Fact]
    public void AttachMonobankInvoice_AfterExpiry_Throws()
    {
        var p = Expired();

        var error = Assert.Throws<InvalidOperationException>(
            () => p.AttachMonobankInvoice(new MonobankInvoiceId("inv-1"), "https://pay.mbnk.biz/inv-1", Now));
        Assert.Equal("payment.invalid_transition", error.Message);
    }

    [Fact]
    public void InitiatePosCharge_AfterExpiry_Throws()
    {
        var p = Expired();

        var error = Assert.Throws<InvalidOperationException>(
            () => p.InitiatePosCharge(new PosOperationToken("token"), Now));
        Assert.Equal("payment.invalid_transition", error.Message);
    }

    // The ordinal contract (AGENTS.md): this enum is persisted by its underlying number, so inserting a
    // value would silently relabel stored rows. Expired must be last, and the values before it must not
    // have moved. A rename is free; a renumber is a data corruption with no exception to point at.
    [Fact]
    public void PaymentStatus_OrdinalsAreStable()
    {
        Assert.Equal(1, (int)PaymentStatus.Pending);
        Assert.Equal(2, (int)PaymentStatus.Completed);
        Assert.Equal(3, (int)PaymentStatus.Failed);
        Assert.Equal(4, (int)PaymentStatus.Refunded);
        Assert.Equal(5, (int)PaymentStatus.Accepted);
        Assert.Equal(6, (int)PaymentStatus.RefundOwed);
        Assert.Equal(7, (int)PaymentStatus.Expired);
    }
}
