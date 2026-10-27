using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #3832 / owner ruling on #3845 — a refusal starts a grace window; only its expiry ends the attempt for the
// thing the money was for. The point of the transition is what it does NOT do: it must not restate a
// refusal as an expiry, because the host reads the status and IsSettleable is keyed on it.
public sealed class PaymentFailureLapseTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static Payment Pending() =>
        Payment.Create(Tenant, OrderId.New(), Client, $"order-{Guid.NewGuid():N}", 10000, "Test payment");

    private static Payment Refused()
    {
        var p = Pending();
        p.MarkFailed("card_declined", "{}", Now);
        return p;
    }

    [Fact]
    public void LapseAfterFailure_FromFailed_EmitsPaymentAbandonmentLapsed()
    {
        var p = Refused();

        p.LapseAfterFailure(Now.AddMinutes(30));

        Assert.Equal(Now.AddMinutes(30), p.FailureLapsedAt);
        Assert.Single(p.DomainEvents.OfType<PaymentAbandonmentLapsed>());
    }

    // The whole reason this is not `Expire()` widened to accept Failed. The host's money view reads STATUS:
    // a declined card that quietly became "expired" tells the studio the client drifted off, when in fact
    // their bank refused them — and the FailureCode that says which is the only thing a host can act on.
    [Fact]
    public void LapseAfterFailure_LeavesTheRowFailed_WithItsFailureCode()
    {
        var p = Refused();

        p.LapseAfterFailure(Now.AddMinutes(30));

        Assert.Equal(PaymentStatus.Failed, p.Status);
        Assert.Equal("card_declined", p.FailureCode);
        Assert.Null(p.ExpiredAt);
    }

    // The other half of that reasoning: IsSettleable is Pending-or-Expired, so had the lapse relabelled the
    // row, a late "success" would settle a charge the client was already told had failed.
    [Fact]
    public void LapseAfterFailure_DoesNotMakeTheRowSettleableAgain()
    {
        var p = Refused();

        p.LapseAfterFailure(Now.AddMinutes(30));

        Assert.False(p.IsSettleable);
        Assert.Equal("payment.invalid_transition",
            Assert.Throws<InvalidOperationException>(() => p.MarkCompleted("{}", Now.AddMinutes(31))).Message);
    }

    // The sweep is at-least-once, so it will see the same row twice. A second event would release a second
    // seat — or, after a rebooking, someone else's.
    [Fact]
    public void LapseAfterFailure_IsIdempotentOnRepeat()
    {
        var p = Refused();
        p.LapseAfterFailure(Now.AddMinutes(30));
        var firstLapse = p.FailureLapsedAt;

        p.LapseAfterFailure(Now.AddHours(2));

        Assert.Equal(firstLapse, p.FailureLapsedAt);
        Assert.Single(p.DomainEvents.OfType<PaymentAbandonmentLapsed>());
    }

    // A grace window belongs to a refusal and to nothing else. A Pending row has not been refused yet, and
    // a Completed one took the money — lapsing either would release a seat that is not free.
    [Theory]
    [InlineData(PaymentStatus.Pending)]
    [InlineData(PaymentStatus.Completed)]
    [InlineData(PaymentStatus.Expired)]
    public void LapseAfterFailure_RefusesAnyStatusButFailed(PaymentStatus status)
    {
        var p = Pending();

        switch (status)
        {
            case PaymentStatus.Completed:
                p.MarkCompleted("{}", Now);
                break;
            case PaymentStatus.Expired:
                p.Expire(Now);
                break;
        }

        Assert.Equal(status, p.Status);
        Assert.Equal("payment.invalid_transition",
            Assert.Throws<InvalidOperationException>(() => p.LapseAfterFailure(Now.AddMinutes(30))).Message);
    }
}
