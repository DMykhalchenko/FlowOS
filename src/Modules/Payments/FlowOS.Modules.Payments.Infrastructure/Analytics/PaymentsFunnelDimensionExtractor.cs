// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Analytics;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Domain.Events;

namespace FlowOS.Modules.Payments.Infrastructure.Analytics;

// Provider and funnel outcome for the payments events named in #4149. Read off the event's OWN type
// name, not a field inside Payload: most payment events carry no explicit "provider" property because
// the TYPE already says which provider raised it (PaymentX = LiqPay, MonobankPaymentX = Monobank,
// PosChargeX = the in-person terminal) — a payload field would be guessed at best, absent at worst.
//
// #4634 (research: #4630) moved this out of BuildingBlocks.Infrastructure, where it was another
// module's event taxonomy accumulating in the shared kernel with no reference back to the Payments
// events it classifies. It now lives in Payments.Infrastructure, next to those events, and every
// Catalog key is `nameof(X)` against a real Payments.Domain.Events type instead of a hand-typed
// string literal — a rename is a compile error here, the same fix shape #4632 applied to the outbox
// consumer registry, and for the same reason: AnalyticsProjector reads a durable OutboxMessage row,
// not the live event object, so the decision is unavoidably keyed by a string at this boundary — the
// fix is making that string compiler-checked, not eliminating it via double dispatch on a type that no
// longer exists by the time this runs.
public sealed class PaymentsFunnelDimensionExtractor : IAnalyticsDimensionExtractor
{
    // Provider is "Unknown" for events that are Payments-module facts but not themselves provider-
    // specific: Order-level lifecycle (OrderCreated/OrderVoided/OrderAbandonedWithoutAttempt) and the
    // refund family, which is a reversal of an earlier charge rather than a new provider interaction.
    // These stay classified here deliberately rather than being forced onto a provider-identity
    // interface that doesn't fit their meaning (#4630's finding).
    private static readonly IReadOnlyDictionary<string, (string Provider, string Outcome)> Catalog =
        new Dictionary<string, (string Provider, string Outcome)>(StringComparer.Ordinal)
        {
            [nameof(OrderCreated)] = ("Unknown", "OrderCreated"),
            [nameof(OrderVoided)] = ("Unknown", "Voided"),
            [nameof(OrderAbandonedWithoutAttempt)] = ("Unknown", "Abandoned"),
            [nameof(PaymentCreated)] = ("LiqPay", "Created"),
            [nameof(PaymentAccepted)] = ("LiqPay", "Accepted"),
            [nameof(PaymentCompleted)] = ("LiqPay", "Completed"),
            [nameof(PaymentFailed)] = ("LiqPay", "Failed"),
            [nameof(PaymentExpired)] = ("LiqPay", "Expired"),
            [nameof(PaymentAbandonmentLapsed)] = ("Unknown", "AbandonmentLapsed"),
            [nameof(MonobankInvoiceCreated)] = ("Monobank", "Created"),
            [nameof(MonobankPaymentCompleted)] = ("Monobank", "Completed"),
            [nameof(MonobankPaymentFailed)] = ("Monobank", "Failed"),
            [nameof(MonobankPaymentSettledAfterFailure)] = ("Monobank", "SettledAfterFailure"),
            [nameof(PosChargeInitiated)] = ("POS", "Initiated"),
            [nameof(PosChargeCompleted)] = ("POS", "Completed"),
            [nameof(PosChargeFailed)] = ("POS", "Failed"),
            [nameof(PaymentRefunded)] = ("Unknown", "Refunded"),
            [nameof(PaymentRefundConfirmed)] = ("Unknown", "RefundConfirmed"),
            [nameof(PaymentRefundRejected)] = ("Unknown", "RefundRejected"),
            [nameof(PaymentRefundOwed)] = ("Unknown", "RefundOwed"),
            [nameof(PaymentRefundedManually)] = ("Manual", "RefundedManually"),
        };

    public bool TryExtract(OutboxMessage message, out string provider, out string outcome)
    {
        if (Catalog.TryGetValue(ShortTypeName(message.EventType), out var dimensions))
        {
            provider = dimensions.Provider;
            outcome = dimensions.Outcome;
            return true;
        }

        provider = string.Empty;
        outcome = string.Empty;
        return false;
    }

    private static string ShortTypeName(string fullTypeName)
    {
        var lastDot = fullTypeName.LastIndexOf('.');
        return lastDot < 0 ? fullTypeName : fullTypeName[(lastDot + 1)..];
    }
}
