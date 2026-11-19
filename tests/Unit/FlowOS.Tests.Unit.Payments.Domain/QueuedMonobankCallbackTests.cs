// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #8695 — INV-PAY-021: a terminal row can never be replayed, so it holds no ciphertext of the body.
public sealed class QueuedMonobankCallbackTests
{
    private static readonly DateTimeOffset ReceivedAt = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ResolvedAt = ReceivedAt.AddMinutes(5);

    private static QueuedMonobankCallback Pending() =>
        QueuedMonobankCallback.Received(
            new TenantId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
            new MonobankInvoiceId("inv_1"), new PaymentId(Guid.Parse("22222222-2222-2222-2222-222222222222")),
            isWalletCallback: true, bodyHash: "hash-of-body", rawBodyCipherText: "cipher-of-body-with-card-token", xSignBase64: "sig", ReceivedAt);

    [Fact]
    public void Received_HoldsTheCiphertextAndSignatureAsPending()
    {
        var queued = Pending();

        Assert.Equal(QueuedCallbackStatus.Pending, queued.Status);
        Assert.Equal("cipher-of-body-with-card-token", queued.RawBodyCipherText);
        Assert.Equal("sig", queued.XSignBase64);
        Assert.Null(queued.ResolvedAt);
    }

    [Theory]
    [InlineData(QueuedCallbackStatus.Replayed)]
    [InlineData(QueuedCallbackStatus.Expired)]
    [InlineData(QueuedCallbackStatus.VerificationFailed)]
    public void ATerminalQueuedCallback_NoLongerHoldsTheCiphertextOfItsBody(QueuedCallbackStatus terminal)
    {
        var queued = Pending();

        Resolve(queued, terminal);

        Assert.Equal(terminal, queued.Status);
        Assert.Equal(ResolvedAt, queued.ResolvedAt);
        Assert.Equal(string.Empty, queued.RawBodyCipherText);
        Assert.Equal(string.Empty, queued.XSignBase64);
    }

    [Theory]
    [InlineData(QueuedCallbackStatus.Replayed)]
    [InlineData(QueuedCallbackStatus.Expired)]
    [InlineData(QueuedCallbackStatus.VerificationFailed)]
    public void ATerminalQueuedCallback_RefusesAnyFurtherTransition(QueuedCallbackStatus terminal)
    {
        var queued = Pending();
        Resolve(queued, terminal);

        Assert.Equal("payment.queued_callback_invalid_transition",
            Assert.Throws<InvalidOperationException>(() => queued.MarkReplayed(ResolvedAt)).Message);
        Assert.Equal("payment.queued_callback_invalid_transition",
            Assert.Throws<InvalidOperationException>(() => queued.MarkExpired(ResolvedAt)).Message);
        Assert.Equal("payment.queued_callback_invalid_transition",
            Assert.Throws<InvalidOperationException>(() => queued.MarkVerificationFailed(ResolvedAt)).Message);
    }

    private static void Resolve(QueuedMonobankCallback queued, QueuedCallbackStatus terminal)
    {
        switch (terminal)
        {
            case QueuedCallbackStatus.Replayed: queued.MarkReplayed(ResolvedAt); break;
            case QueuedCallbackStatus.Expired: queued.MarkExpired(ResolvedAt); break;
            default: queued.MarkVerificationFailed(ResolvedAt); break;
        }
    }
}
