using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// INV-PAY-021 — a held callback leaves Pending exactly once; Replayed, Expired and VerificationFailed are final.
public sealed class QueuedMonobankCallbackTests
{
    private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);

    private static QueuedMonobankCallback Pending() =>
        QueuedMonobankCallback.Received(
            TenantId.New(), new MonobankInvoiceId("inv-1"), PaymentId.New(), isWalletCallback: false,
            rawBodyCipherText: "cipher", xSignBase64: "sig", Now);

    private static void Move(QueuedMonobankCallback callback, QueuedCallbackStatus to, DateTimeOffset at)
    {
        switch (to)
        {
            case QueuedCallbackStatus.Replayed: callback.MarkReplayed(at); break;
            case QueuedCallbackStatus.Expired: callback.MarkExpired(at); break;
            case QueuedCallbackStatus.VerificationFailed: callback.MarkVerificationFailed(at); break;
            default: throw new ArgumentOutOfRangeException(nameof(to));
        }
    }

    [Fact]
    public void Received_StartsPending_WithNoResolutionTime()
    {
        var callback = Pending();

        Assert.Equal(QueuedCallbackStatus.Pending, callback.Status);
        Assert.Null(callback.ResolvedAt);
        Assert.Equal(Now, callback.ReceivedAt);
    }

    [Theory]
    [InlineData(QueuedCallbackStatus.Replayed)]
    [InlineData(QueuedCallbackStatus.Expired)]
    [InlineData(QueuedCallbackStatus.VerificationFailed)]
    public void FromPending_EachTerminalTransition_SetsStatusAndResolvedAt(QueuedCallbackStatus target)
    {
        var callback = Pending();
        var at = Now.AddMinutes(5);

        Move(callback, target, at);

        Assert.Equal(target, callback.Status);
        Assert.Equal(at, callback.ResolvedAt);
    }

    [Theory]
    [InlineData(QueuedCallbackStatus.Replayed, QueuedCallbackStatus.Replayed)]
    [InlineData(QueuedCallbackStatus.Replayed, QueuedCallbackStatus.Expired)]
    [InlineData(QueuedCallbackStatus.Replayed, QueuedCallbackStatus.VerificationFailed)]
    [InlineData(QueuedCallbackStatus.Expired, QueuedCallbackStatus.Replayed)]
    [InlineData(QueuedCallbackStatus.Expired, QueuedCallbackStatus.Expired)]
    [InlineData(QueuedCallbackStatus.Expired, QueuedCallbackStatus.VerificationFailed)]
    [InlineData(QueuedCallbackStatus.VerificationFailed, QueuedCallbackStatus.Replayed)]
    [InlineData(QueuedCallbackStatus.VerificationFailed, QueuedCallbackStatus.Expired)]
    [InlineData(QueuedCallbackStatus.VerificationFailed, QueuedCallbackStatus.VerificationFailed)]
    public void FromATerminalStatus_AnyFurtherTransition_IsRefused_AndChangesNothing(
        QueuedCallbackStatus first, QueuedCallbackStatus second)
    {
        var callback = Pending();
        var resolvedAt = Now.AddMinutes(5);
        Move(callback, first, resolvedAt);

        var error = Assert.Throws<InvalidOperationException>(() => Move(callback, second, Now.AddMinutes(9)));

        Assert.Equal("payment.queued_callback_invalid_transition", error.Message);
        Assert.Equal(first, callback.Status);
        Assert.Equal(resolvedAt, callback.ResolvedAt);
    }
}
