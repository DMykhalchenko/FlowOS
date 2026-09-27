// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

// #4337 — which RAIL a provider settles on: online (the payer is remote, the studio is not) or in person
// (the payer is standing at the desk with a card). The distinction had never needed a name because every
// caller wanted "a connected provider" regardless — the Pro gate is the first rule that applies to one rail
// and not the other, since the owner's 2026-08-23 decision prices ONLINE acceptance and leaves paying at the
// studio free, and PrivatBank's «Термінал» is paying at the studio with a card rather than cash.
//
// A fact about the provider, so it lives beside the enum rather than as a switch in the settings body: the
// next surface that must tell the rails apart (a payment-timing policy, a fee model) reads the same answer.
public static class PaymentProviderRail
{
    // Declared as an exhaustive switch, NOT as `!= PrivatBankTerminal`: a new provider must be classified
    // deliberately, and the compiler's unhandled-value path here throws instead of silently defaulting a new
    // rail into "online" — which would silently put it behind a paywall (or silently outside one).
    public static bool IsOnline(this PaymentProvider provider) => provider switch
    {
        PaymentProvider.Monobank => true,
        PaymentProvider.LiqPay => true,
        PaymentProvider.PrivatBankTerminal => false,
        // #6406 — owner ruling 2026-09-26: what DEC-082/DEC-093 make free is a card present at the desk, not
        // which bank issued the terminal app, so monobank's Tap-to-Phone is the same rail as PrivatBank's.
        PaymentProvider.MonobankTerminal => false,
        _ => throw new InvalidOperationException("payment.provider_rail_unclassified"),
    };
}
