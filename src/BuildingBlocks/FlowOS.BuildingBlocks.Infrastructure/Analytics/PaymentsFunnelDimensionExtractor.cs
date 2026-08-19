// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.BuildingBlocks.Infrastructure.Analytics;

// Provider and funnel outcome for the payments events named in #4149. Read off the event's OWN type
// name, not a field inside Payload: most payment events carry no explicit "provider" property because
// the TYPE already says which provider raised it (PaymentX = LiqPay, MonobankPaymentX = Monobank,
// PosChargeX = the in-person terminal) — a payload field would be guessed at best, absent at worst.
public sealed class PaymentsFunnelDimensionExtractor : IAnalyticsDimensionExtractor
{
    private static readonly IReadOnlyDictionary<string, (string Provider, string Outcome)> Catalog =
        new Dictionary<string, (string Provider, string Outcome)>(StringComparer.Ordinal)
        {
            ["OrderCreated"] = ("Unknown", "OrderCreated"),
            ["OrderVoided"] = ("Unknown", "Voided"),
            ["OrderAbandonedWithoutAttempt"] = ("Unknown", "Abandoned"),
            ["PaymentCreated"] = ("LiqPay", "Created"),
            ["PaymentAccepted"] = ("LiqPay", "Accepted"),
            ["PaymentCompleted"] = ("LiqPay", "Completed"),
            ["PaymentFailed"] = ("LiqPay", "Failed"),
            ["PaymentExpired"] = ("LiqPay", "Expired"),
            ["PaymentAbandonmentLapsed"] = ("Unknown", "AbandonmentLapsed"),
            ["MonobankInvoiceCreated"] = ("Monobank", "Created"),
            ["MonobankPaymentCompleted"] = ("Monobank", "Completed"),
            ["MonobankPaymentFailed"] = ("Monobank", "Failed"),
            ["PosChargeInitiated"] = ("POS", "Initiated"),
            ["PosChargeCompleted"] = ("POS", "Completed"),
            ["PosChargeFailed"] = ("POS", "Failed"),
            ["PaymentRefunded"] = ("Unknown", "Refunded"),
            ["PaymentRefundConfirmed"] = ("Unknown", "RefundConfirmed"),
            ["PaymentRefundRejected"] = ("Unknown", "RefundRejected"),
            ["PaymentRefundOwed"] = ("Unknown", "RefundOwed"),
            ["PaymentRefundedManually"] = ("Manual", "RefundedManually"),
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
