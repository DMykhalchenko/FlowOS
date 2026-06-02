using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

public sealed class PaymentTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static Payment Pending(long kopecks = 10000) =>
        Payment.Create(Tenant, Client, $"order-{Guid.NewGuid():N}", kopecks, "Test payment");

    [Fact]
    public void Create_ValidInput_EmitsPaymentCreated()
    {
        var p = Pending();
        Assert.Equal(PaymentStatus.Pending, p.Status);
        Assert.Single(p.DomainEvents.OfType<PaymentCreated>());
    }

    [Fact]
    public void Create_ZeroAmount_Throws()
        => Assert.Throws<InvalidOperationException>(() => Pending(0));

    [Fact]
    public void MarkCompleted_FromPending_EmitsPaymentCompleted()
    {
        var p = Pending();
        p.MarkCompleted("callback_data", Now);
        Assert.Equal(PaymentStatus.Completed, p.Status);
        Assert.Single(p.DomainEvents.OfType<PaymentCompleted>());
    }

    [Fact]
    public void MarkCompleted_FromCompleted_Throws()
    {
        var p = Pending();
        p.MarkCompleted("data", Now);
        Assert.Throws<InvalidOperationException>(() => p.MarkCompleted("data2", Now));
    }

    [Fact]
    public void MarkFailed_FromPending_EmitsPaymentFailed()
    {
        var p = Pending();
        p.MarkFailed("err_declined", "callback", Now);
        Assert.Equal(PaymentStatus.Failed, p.Status);
        Assert.Equal("err_declined", p.FailureCode);
        Assert.Single(p.DomainEvents.OfType<PaymentFailed>());
    }

    [Fact]
    public void MarkRefunded_FromCompleted_EmitsPaymentRefunded()
    {
        var p = Pending();
        p.MarkCompleted("data", Now);
        p.MarkRefunded(Now);
        Assert.Equal(PaymentStatus.Refunded, p.Status);
        Assert.Single(p.DomainEvents.OfType<PaymentRefunded>());
    }

    [Fact]
    public void MarkRefunded_FromPending_Throws()
    {
        var p = Pending();
        Assert.Throws<InvalidOperationException>(() => p.MarkRefunded(Now));
    }
}
