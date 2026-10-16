using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// D24-A0-4 — the event names the payer, so the inbox can tell the person that a refund is on its way.
public sealed class PaymentRefundOwedEventTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

    private static PaymentRefundOwed Owed(PaymentClientId payer)
    {
        var payment = Payment.Create(Tenant, OrderId.New(), payer, $"order-{Guid.NewGuid():N}", 10_000, "Хатха-йога");
        payment.MarkCompleted("{}", Now);
        payment.ClearDomainEvents();

        payment.MarkRefundOwed(RefundOwedReason.All.First(), Now);

        return Assert.IsType<PaymentRefundOwed>(Assert.Single(payment.DomainEvents));
    }

    [Fact]
    public void ThePayerWhoIsAPlatformActor_IsNamedOnTheEvent()
    {
        var actor = PlatformActorId.New();

        var owed = Owed(PaymentClientId.ForPlatformActor(actor));

        Assert.Equal(actor, owed.PayerActorId);
        Assert.Equal(Tenant, owed.TenantId);
    }

    [Fact]
    public void ThePayerWhoIsOnlyACrmClient_IsNotInventedAsAnActor()
    {
        var owed = Owed(PaymentClientId.ForCrmClient(Guid.NewGuid()));

        Assert.Null(owed.PayerActorId);
    }

    [Fact]
    public void TheNamedPayer_SurvivesTheOutboxRoundTrip()
    {
        var actor = PlatformActorId.New();
        var owed = Owed(PaymentClientId.ForPlatformActor(actor));

        var back = JsonSerializer.Deserialize<PaymentRefundOwed>(JsonSerializer.Serialize(owed));

        Assert.NotNull(back);
        Assert.Equal(actor, back.PayerActorId);
    }

    [Fact]
    public void AnEventWrittenBeforeTheField_StillDeserialises_WithNoPayer()
    {
        var json = JsonSerializer.Serialize(new
        {
            TenantId = Tenant,
            PaymentId = PaymentId.New(),
            OrderId = "order-1",
            Reason = RefundOwedReason.All.First(),
            OccurredAt = Now,
        });

        var owed = JsonSerializer.Deserialize<PaymentRefundOwed>(json);

        Assert.NotNull(owed);
        Assert.Null(owed.PayerActorId);
    }
}
