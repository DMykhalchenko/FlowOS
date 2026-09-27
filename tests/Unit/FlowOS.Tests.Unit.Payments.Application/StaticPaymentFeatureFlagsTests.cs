// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Registry;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #6406 — monobank issues the Tap-to-Phone integrator id to FlowOS, and no charge can be started without it,
// so the provider is offered only while the platform holds one. The other providers must not move.
public sealed class StaticPaymentFeatureFlagsTests
{
    private static StaticPaymentFeatureFlags FlagsWith(string? integratorId) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [StaticPaymentFeatureFlags.MonobankTerminalIntegratorIdKey] = integratorId,
        }).Build());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void MonobankTerminal_IsOff_WithoutAnIntegratorId(string? integratorId)
        => Assert.False(FlagsWith(integratorId).IsProviderEnabled(PaymentProvider.MonobankTerminal));

    // Control for the test above: the SAME flags class with a value turns it on, so "off" is about the
    // missing configuration and not about the provider being unconditionally disabled.
    [Fact]
    public void MonobankTerminal_IsOn_WithAnIntegratorId()
        => Assert.True(FlagsWith("19122dda-f00b-46cd-8033-0e20d23f3b78").IsProviderEnabled(PaymentProvider.MonobankTerminal));

    [Theory]
    [InlineData(null)]
    [InlineData("19122dda-f00b-46cd-8033-0e20d23f3b78")]
    public void TheOtherProviders_DoNotDependOnIt(string? integratorId)
    {
        var flags = FlagsWith(integratorId);

        Assert.True(flags.IsProviderEnabled(PaymentProvider.Monobank));
        Assert.True(flags.IsProviderEnabled(PaymentProvider.LiqPay));
        Assert.True(flags.IsProviderEnabled(PaymentProvider.PrivatBankTerminal));
    }
}
