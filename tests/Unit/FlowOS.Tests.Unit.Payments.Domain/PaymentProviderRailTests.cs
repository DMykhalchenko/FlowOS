// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #4337 — the rail decides whether the Pro gate applies (owner ruling 2026-08-23): Pro prices accepting
// money from a payer who is NOT in the room. Getting this wrong in either direction is a pricing bug, not a
// cosmetic one — an online rail misread as in-person is a paywall with a hole, and the Terminal misread as
// online charges for what the free plan is defined by.
public sealed class PaymentProviderRailTests
{
    [Theory]
    [InlineData(PaymentProvider.Monobank)]
    [InlineData(PaymentProvider.LiqPay)]
    public void OnlineProviders_AreOnline(PaymentProvider provider) => Assert.True(provider.IsOnline());

    [Fact]
    public void PrivatBankTerminal_IsInPerson() => Assert.False(PaymentProvider.PrivatBankTerminal.IsOnline());

    // #6406 — owner ruling 2026-09-26: the free thing is a card present at the desk, not which bank issued the
    // terminal app. Misread as online, a monobank-only studio would be charged Pro for «Оплата в студії».
    [Fact]
    public void MonobankTerminal_IsInPerson() => Assert.False(PaymentProvider.MonobankTerminal.IsOnline());

    // The switch is exhaustive on purpose: a provider added to the enum and not classified here must fail
    // loudly rather than default into (or out of) the paywall. This is the assertion that makes the next
    // author's build stop, so it guards the rule rather than restating today's answer.
    [Fact]
    public void UnclassifiedProvider_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => ((PaymentProvider)999).IsOnline());
        Assert.Equal("payment.provider_rail_unclassified", ex.Message);
    }

    // Control for the test above: every value the enum actually declares IS classified, so the throw above
    // is about an unknown provider and not about the helper being broken for real ones.
    [Fact]
    public void EveryDeclaredProvider_IsClassified()
    {
        foreach (var provider in Enum.GetValues<PaymentProvider>())
            _ = provider.IsOnline();
    }
}
