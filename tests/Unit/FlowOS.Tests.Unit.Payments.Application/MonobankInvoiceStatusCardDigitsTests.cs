// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #11072 — the last four digits monobank discloses reach the row when its status says success, on the webhook path and the sweep path alike (both call Apply).
public sealed class MonobankInvoiceStatusCardDigitsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private static Payment WithInvoice()
    {
        var tenant = TenantId.New();
        var payment = Payment.Create(tenant, OrderId.New(), PaymentClientId.ForCrmClient(Guid.NewGuid()), $"order-{Guid.NewGuid():N}", 10000, "Test", provider: PaymentProvider.Monobank);
        payment.AttachMonobankInvoice(new MonobankInvoiceId("inv-1"), "https://pay.example/inv-1", Now);
        return payment;
    }

    [Fact]
    public void Success_WithAMaskedPan_KeepsTheLastFour()
    {
        var payment = WithInvoice();

        var outcome = MonobankInvoiceStatus.Apply(payment, "success", null, """{"status":"success","paymentInfo":{"maskedPan":"444403******4417"}}""", Now);

        Assert.Equal(MonobankStatusOutcome.Completed, outcome);
        Assert.Equal("4417", payment.CardLastDigits);
    }

    [Fact]
    public void Success_WithoutAMaskedPan_KeepsNothing()
    {
        var payment = WithInvoice();

        MonobankInvoiceStatus.Apply(payment, "success", null, """{"status":"success"}""", Now);

        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Null(payment.CardLastDigits);
    }

    [Fact]
    public void AFailure_KeepsNothing_EvenWithAMaskedPan()
    {
        var payment = WithInvoice();

        MonobankInvoiceStatus.Apply(payment, "failure", "59", """{"status":"failure","paymentInfo":{"maskedPan":"444403******4417"}}""", Now);

        Assert.Null(payment.CardLastDigits);
    }
}
