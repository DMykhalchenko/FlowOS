// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// AUD-PAYM-026 (#9069) — Payment.Create read the wall clock itself, so a test of anything that stamps CreatedAt
// (the expiry sweep's window, a refund attempt's age) could not fix the instant.
public sealed class PaymentClockTests
{
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public void Create_StampsCreatedAt_FromTheClockItIsGiven()
    {
        var at = new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

        var payment = Payment.Create(
            TenantId.New(), OrderId.New(), PaymentClientId.ForCrmClient(Guid.NewGuid()), "order-clock-1", 10000, "Хатха-йога",
            clock: new FixedClock(at));

        Assert.Equal(at, payment.CreatedAt);
    }

    [Fact]
    public void Create_WithoutAClock_StillStampsCreatedAt()
    {
        var payment = Payment.Create(
            TenantId.New(), OrderId.New(), PaymentClientId.ForCrmClient(Guid.NewGuid()), "order-clock-2", 10000, "Хатха-йога");

        Assert.NotEqual(default, payment.CreatedAt);
    }
}
