// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

public sealed class QueuedLiqPayCallbackTests
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 22, 9, 0, 0, TimeSpan.Zero);

    private static QueuedLiqPayCallback AQueued() =>
        QueuedLiqPayCallback.Received(TenantId.New(), "order-1", PaymentId.New(), "HASH", "enc:data", "sig", Anchor);

    [Fact]
    public void Received_StartsPending_AndHoldsTheBody()
    {
        var queued = AQueued();

        Assert.Equal(QueuedCallbackStatus.Pending, queued.Status);
        Assert.Equal("enc:data", queued.DataCipherText);
        Assert.Null(queued.ResolvedAt);
    }

    [Fact]
    public void Received_RefusesABlankOrderReference() =>
        Assert.ThrowsAny<ArgumentException>(() => QueuedLiqPayCallback.Received(TenantId.New(), " ", PaymentId.New(), "HASH", "c", "s", Anchor));

    [Theory]
    [InlineData(QueuedCallbackStatus.Replayed)]
    [InlineData(QueuedCallbackStatus.Expired)]
    [InlineData(QueuedCallbackStatus.VerificationFailed)]
    public void EveryTerminalTransition_StampsResolvedAt_AndDiscardsTheBody(QueuedCallbackStatus target)
    {
        var queued = AQueued();
        var at = Anchor.AddMinutes(15);

        switch (target)
        {
            case QueuedCallbackStatus.Replayed: queued.MarkReplayed(at); break;
            case QueuedCallbackStatus.Expired: queued.MarkExpired(at); break;
            default: queued.MarkVerificationFailed(at); break;
        }

        Assert.Equal(target, queued.Status);
        Assert.Equal(at, queued.ResolvedAt);
        Assert.Equal(string.Empty, queued.DataCipherText);
        Assert.Equal(string.Empty, queued.Signature);
    }

    [Fact]
    public void ATerminalRow_CannotMoveAgain()
    {
        var queued = AQueued();
        queued.MarkExpired(Anchor);

        var error = Assert.Throws<InvalidOperationException>(() => queued.MarkReplayed(Anchor));

        Assert.Equal("payment.queued_callback_invalid_transition", error.Message);
    }
}
