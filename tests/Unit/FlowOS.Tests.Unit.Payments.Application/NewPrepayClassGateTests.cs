// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Quotas;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// D52-X66b (2) / DEC-433 (#12216) — a teacher's new prepay-only class is closed from the moment the month's online-payment limit is reached, and only then.
public sealed class NewPrepayClassGateTests
{
    private static readonly PlatformActorId Teacher = new(Guid.Parse("33333333-3333-3333-3333-333333333333"));

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    }

    private sealed class KyivZone : IPaymentsTimeZone
    {
        public TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
    }

    private static NewPrepayClassGate Gate(bool flagOn = true, int? limit = 20, int used = 0)
    {
        var payments = Substitute.For<IPaymentRepository>();
        payments.CountOnlineTakenByPayeeInWindowAsync(Arg.Any<ConnectionOwner>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(used);
        var limits = Substitute.For<IPlanQuotaQuery>();
        limits.LimitAsync(Arg.Any<PlatformActorId>(), QuotaKind.OnlinePaymentsPerMonth, Arg.Any<CancellationToken>()).Returns(limit);
        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(ReleaseFlags.PlatformProLimits).Returns(flagOn);
        return new NewPrepayClassGate(new OnlinePaymentQuota(payments, flags, Substitute.For<IProEntitlementQuery>(), limits, new KyivZone(), new FixedClock()));
    }

    [Fact]
    public async Task AtTheLimit_ItIsClosed() => Assert.True(await Gate(used: 20).IsClosedAsync(Teacher, CancellationToken.None));

    [Fact]
    public async Task PastTheLimit_ItIsClosed() => Assert.True(await Gate(used: 23).IsClosedAsync(Teacher, CancellationToken.None));

    [Fact]
    public async Task BelowTheLimit_ItIsOpen_EvenAtEightyPercent() => Assert.False(await Gate(used: 19).IsClosedAsync(Teacher, CancellationToken.None));

    [Fact]
    public async Task WithTheFlagOff_ItIsOpen_WhateverWasUsed() => Assert.False(await Gate(flagOn: false, used: 50).IsClosedAsync(Teacher, CancellationToken.None));

    [Fact]
    public async Task WithNoLimit_ProOrATrial_ItIsOpen() => Assert.False(await Gate(limit: null, used: 50).IsClosedAsync(Teacher, CancellationToken.None));
}
