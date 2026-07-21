using FlowOS.Modules.Payments.Application.Registry;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #2874 — the registry that replaced PaymentsSettingsBody's hardcoded provider array. It is pure over the
// feature flags, so these prove the filtering + ordering without any Web/DI machinery.
public sealed class PaymentProviderRegistryTests
{
    private sealed class Flags(params PaymentProvider[] enabled) : IPaymentFeatureFlags
    {
        private readonly HashSet<PaymentProvider> _enabled = [.. enabled];
        public bool IsProviderEnabled(PaymentProvider provider) => _enabled.Contains(provider);
    }

    [Fact]
    public void GetEnabledProviders_ReturnsOnlyEnabled_InEnumDeclaredOrder()
    {
        var registry = new PaymentProviderRegistry(new Flags(PaymentProvider.PrivatBankTerminal, PaymentProvider.Monobank));

        // Declared order is Monobank(1), LiqPay(2), PrivatBankTerminal(3) — the result follows the enum, not
        // the order the flags were listed in.
        Assert.Equal([PaymentProvider.Monobank, PaymentProvider.PrivatBankTerminal], registry.GetEnabledProviders());
    }

    [Fact]
    public void AllEnabled_YieldsTheThreeProviders_TheBodyUsedToHardcode()
    {
        var registry = new PaymentProviderRegistry(
            new Flags(PaymentProvider.Monobank, PaymentProvider.LiqPay, PaymentProvider.PrivatBankTerminal));

        Assert.Equal(
            [PaymentProvider.Monobank, PaymentProvider.LiqPay, PaymentProvider.PrivatBankTerminal],
            registry.GetEnabledProviders());
    }

    [Fact]
    public void NoneEnabled_YieldsEmpty()
    {
        var registry = new PaymentProviderRegistry(new Flags());

        Assert.Empty(registry.GetEnabledProviders());
    }

    [Theory]
    [InlineData(PaymentProvider.LiqPay, true)]
    [InlineData(PaymentProvider.Monobank, false)]
    public void IsProviderEnabled_ReflectsTheFlags(PaymentProvider provider, bool expected)
    {
        var registry = new PaymentProviderRegistry(new Flags(PaymentProvider.LiqPay));

        Assert.Equal(expected, registry.IsProviderEnabled(provider));
    }
}
