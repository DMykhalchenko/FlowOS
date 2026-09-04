// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Infrastructure.Analytics;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Infrastructure.Analytics;

// Provider and funnel outcome for the payments events named in #4149. The OUTCOME is read off the
// event's own type name; the PROVIDER is read off the type name only where the type genuinely names it
// (MonobankPaymentX = Monobank, PosChargeX = the in-person terminal), and off the payload everywhere
// else.
//
// That split is the #5065 fix. The original premise here was that the type always names the provider,
// "PaymentX = LiqPay" included — and for the PaymentX family that was never true: Payment.Create is
// the single factory every rail goes through, Payment.Accept is reached by cash/comp/reschedule-credit
// commands, Payment.Expire is raised by a sweep that filters on Status and CreatedAt with no Provider
// filter at all (plus by MonobankInvoiceStatus, by hand, on a monobank row), and Payment.LapseAfterFailure
// sweeps refusals the same way — a refusal is set by the monobank and POS paths as readily as the LiqPay
// one. So a studio on monobank was shown LiqPay abandonment it had no LiqPay connection for, while its
// monobank abandonment read as zero. Those four now carry Payment.Provider on the event, because the fact is
// not recoverable downstream: AnalyticsProjector reads a durable OutboxMessage row long after the
// aggregate is gone, and a lookup back into the payments table would also break the rebuild guarantee
// (the projection is a pure function of the log and the cursor, nothing else).
//
// PaymentCompleted / PaymentFailed stay type-derived LiqPay because they are: ProcessLiqPayCallback is
// their only caller, monobank and POS settle through MarkCompletedByMonobank / MarkPosChargeCompleted
// and raise their own events. A second caller for either would have to carry the provider the same way.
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
    private const string Unknown = "Unknown";

    // A null Provider means "the type does not name it — read the payload". It is NOT the same as the
    // literal "Unknown" below, which is a decided answer: Order-level lifecycle
    // (OrderCreated/OrderVoided/OrderAbandonedWithoutAttempt) and the refund family are Payments-module
    // facts that are not themselves provider interactions — a refund reverses an earlier charge rather
    // than opening a new one — and stay classified here deliberately rather than being forced onto a
    // provider-identity interface that doesn't fit their meaning (#4630's finding).
    private static readonly IReadOnlyDictionary<string, (string? Provider, string Outcome)> Catalog =
        new Dictionary<string, (string? Provider, string Outcome)>(StringComparer.Ordinal)
        {
            [nameof(OrderCreated)] = (Unknown, "OrderCreated"),
            [nameof(OrderVoided)] = (Unknown, "Voided"),
            [nameof(OrderAbandonedWithoutAttempt)] = (Unknown, "Abandoned"),
            [nameof(PaymentCreated)] = (null, "Created"),
            [nameof(PaymentAccepted)] = (null, "Accepted"),
            [nameof(PaymentCompleted)] = ("LiqPay", "Completed"),
            [nameof(PaymentFailed)] = ("LiqPay", "Failed"),
            [nameof(PaymentExpired)] = (null, "Expired"),
            [nameof(PaymentAbandonmentLapsed)] = (null, "AbandonmentLapsed"),
            [nameof(MonobankInvoiceCreated)] = ("Monobank", "Created"),
            [nameof(MonobankPaymentCompleted)] = ("Monobank", "Completed"),
            [nameof(MonobankPaymentFailed)] = ("Monobank", "Failed"),
            [nameof(MonobankPaymentSettledAfterFailure)] = ("Monobank", "SettledAfterFailure"),
            [nameof(PosChargeInitiated)] = ("POS", "Initiated"),
            [nameof(PosChargeCompleted)] = ("POS", "Completed"),
            [nameof(PosChargeFailed)] = ("POS", "Failed"),
            [nameof(PaymentRefunded)] = (Unknown, "Refunded"),
            [nameof(PaymentRefundConfirmed)] = (Unknown, "RefundConfirmed"),
            [nameof(PaymentRefundRejected)] = (Unknown, "RefundRejected"),
            [nameof(PaymentRefundOwed)] = (Unknown, "RefundOwed"),
            [nameof(PaymentRefundedManually)] = ("Manual", "RefundedManually"),
        };

    public bool TryExtract(OutboxMessage message, out string provider, out string outcome)
    {
        if (Catalog.TryGetValue(ShortTypeName(message.EventType), out var dimensions))
        {
            provider = dimensions.Provider ?? ProviderFromPayload(message.Payload);
            outcome = dimensions.Outcome;
            return true;
        }

        provider = string.Empty;
        outcome = string.Empty;
        return false;
    }

    // Deliberately does NOT throw on a payload it cannot read, even though the extractor contract
    // permits it: the caller treats a throw as a declined row, which would drop the OUTCOME too — and
    // the outcome is known from the type alone, so a bad payload has no business costing it. A row
    // written before the provider was on these events has no such property and lands here as well, so
    // "Unknown" also means "the log predates #5065", which is honest: it was a LiqPay guess before.
    private static string ProviderFromPayload(string payload)
    {
        ProviderCarrier? carrier;

        try
        {
            carrier = JsonSerializer.Deserialize<ProviderCarrier>(payload);
        }
        catch (JsonException)
        {
            return Unknown;
        }

        return carrier?.Provider switch
        {
            PaymentProvider.LiqPay => "LiqPay",
            PaymentProvider.Monobank => "Monobank",
            PaymentProvider.PrivatBankTerminal => "POS",
            // Null is a settlement that never touched a real-money provider (Cash/Comp/WriteOff); an
            // unmapped number is a PaymentProvider added without a bucket here. Both are "Unknown"
            // rather than a guess, and neither may stop the row being counted.
            _ => Unknown,
        };
    }

    // Reads ONE property out of the durable payload and ignores the rest, so it does not have to track
    // the shape of three different events — nor break when one of them gains a field.
    private sealed record ProviderCarrier([property: JsonPropertyName("Provider")] PaymentProvider? Provider);

    private static string ShortTypeName(string fullTypeName)
    {
        var lastDot = fullTypeName.LastIndexOf('.');
        return lastDot < 0 ? fullTypeName : fullTypeName[(lastDot + 1)..];
    }
}
