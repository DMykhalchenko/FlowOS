// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Infrastructure.Analytics;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Infrastructure.Analytics;

// Provider and funnel outcome for the payments events named in #4149. The OUTCOME is read off the
// event's own type name, except where one type carries two different facts — PaymentCreated is raised
// both by a checkout and by a refund attempt, and only the payload separates them (#5077, below). The
// PROVIDER is read off the type name only where the type genuinely names it (MonobankPaymentX = Monobank,
// PosChargeX = the in-person terminal), and off the payload everywhere else.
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
    private const string Created = "Created";
    private const string RefundCreated = "RefundCreated";
    private const string Expired = "Expired";
    private const string RefundExpired = "RefundExpired";

    // #5077/#5081 — the outcomes a REFUND ATTEMPT reaches through an event a checkout also raises, and
    // the outcome it gets instead. A refund attempt is opened by Payment.CreateRefundAttempt through the
    // same PaymentCreated a checkout raises, and it is reaped to Expired by the same sweep that reaps a
    // stale checkout (GetStalePendingAsync filters on Status/CreatedAt with no Kind filter), so without
    // this split a studio's Created and Expired both counted refunds as checkout activity on the rail the
    // refund was reversing — inflating Created and inflating abandonment at the same time.
    //
    // Two entries, and the boundary is what a SWEEP can reach, not every outcome a refund row can.
    //
    // PaymentAbandonmentLapsed is deliberately absent: it comes from GetLapsedFailuresAsync, which filters
    // `Status == Failed`, while a rejected refund lands in `RefundFailed` (MarkRefundRejected) — a status
    // that sweep never matches. #5081's own body claimed otherwise; asserting it would have fixed a defect
    // that does not exist.
    //
    // `Accepted` is absent for a different and weaker reason, so do not read this table as exhaustive.
    // Payment.Accept gates on IsSettleable alone with no Kind guard, and a refund attempt is Pending by
    // construction — so a host confirming a pending row by hand raises PaymentAccepted and the funnel
    // counts it as a checkout on the rail the refund was reversing. It is not covered here because the
    // fix is not this table: PaymentAccepted carries no Kind, and whether a refund row should be
    // acceptable AT ALL is a domain question, not a reporting one. Splitting the outcome first would make
    // the funnel read correctly about a transition that should probably not exist. Tracked as #5084.
    private static readonly IReadOnlyDictionary<string, string> RefundOutcomes =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Created] = RefundCreated,
            [Expired] = RefundExpired,
        };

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
            [nameof(PaymentCreated)] = (null, Created),
            [nameof(PaymentAccepted)] = (null, "Accepted"),
            [nameof(PaymentCompleted)] = ("LiqPay", "Completed"),
            [nameof(PaymentFailed)] = ("LiqPay", "Failed"),
            [nameof(PaymentExpired)] = (null, Expired),
            [nameof(PaymentAbandonmentLapsed)] = (null, "AbandonmentLapsed"),
            // #5082 — "Initiated", NOT Created, and this is the POS shape rather than a new one.
            // CreateMonobankInvoiceCommand calls Payment.Create(provider: Monobank) and then
            // AttachMonobankInvoice on the same aggregate in ONE SaveChanges, so a single monobank
            // checkout raises PaymentCreated (Created, via its Monobank payload since #5065) AND this
            // event. While both mapped to Created the Monobank rail counted every checkout twice, and any
            // Created-to-Completed conversion for Monobank read about HALF its true value — uniformly,
            // which is why it never looked like an error.
            //
            // InitiatePosChargeCommand has the identical two-event shape (Payment.Create then
            // InitiatePosCharge) and PosChargeInitiated has always been "Initiated", so POS never
            // double-counted. Monobank was the outlier; this makes the three rails symmetric — one
            // Created per checkout everywhere, and the provider-side "the charge was opened at the
            // provider" step under its own outcome on the two rails that have one.
            //
            // A REBUILD REPAIRS HISTORY HERE, and it is the #5077/#5081 splits that it cannot repair —
            // the reverse of what it looks like. AnalyticsProjector keeps its own cursor and its header
            // states the contract: "reset the cursor to zero, delete the rollups, run again, and the
            // numbers must come back identical, because the projection is a pure function of (log
            // contents, cursor position) and nothing else." So replaying the log sends every historical
            // MonobankInvoiceCreated through this table and reclassifies it. The Kind splits get no such
            // second chance: a payload written before Kind existed does not grow one on replay.
            //
            // The cost of that, which belongs next to the rule rather than in an incident: for rows
            // predating this change a rebuild NO LONGER reproduces the same numbers, so the projector's
            // exactness invariant is broken across this commit by design. Standing rollups keep the
            // doubled Monobank Created they were written with until someone rebuilds.
            [nameof(MonobankInvoiceCreated)] = ("Monobank", "Initiated"),
            [nameof(MonobankPaymentCompleted)] = ("Monobank", "Completed"),
            [nameof(MonobankPaymentFailed)] = ("Monobank", "Failed"),
            [nameof(MonobankPaymentSettledAfterFailure)] = ("Monobank", "SettledAfterFailure"),
            // #5886 — the LiqPay mirror of the entry directly above.
            [nameof(LiqPayPaymentSettledAfterFailure)] = ("LiqPay", "SettledAfterFailure"),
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
            // Read once, because both dimensions can need it: PaymentCreated is the only entry whose
            // provider AND outcome are both payload-decided, and it is also the only one that can be a
            // refund attempt.
            var carrier = dimensions.Provider is null ? PayloadCarrier(message.Payload) : null;
            provider = dimensions.Provider ?? ProviderFrom(carrier);
            outcome = OutcomeFrom(dimensions.Outcome, carrier);
            return true;
        }

        provider = string.Empty;
        outcome = string.Empty;
        return false;
    }

    // #5077 — a refund ATTEMPT is not a checkout. Payment.CreateRefundAttempt opens its refund row through
    // the same PaymentCreated the LiqPay/monobank/POS checkout raises, so until the event carried Kind the
    // type could not tell the two apart and Created counted charges plus refunds: a studio with 100 charges
    // and 20 refunds read 120 Created on that rail, and every Created-to-Completed conversion (and
    // Created-minus-Completed abandonment) derived from it was inflated by the refund count.
    //
    // It keeps its NAMED provider rather than joining the Unknown refund family: a refund attempt really is
    // a call to that rail (SettleRefundCommand dispatches on Payment.Provider, DEC-094 rule 1), unlike
    // PaymentRefunded/RefundConfirmed/RefundRejected/RefundOwed, which record the outcome of it and are
    // Payments-module facts. Splitting it out by OUTCOME rather than by provider is what keeps both true.
    //
    // A row written before this shipped has no Kind property, deserializes as null and stays in Created —
    // which is what it has always been counted as, so no historical count silently changes shape.
    //
    // #5077 scoped this to Created and named the bucket it left dirty; #5081 is that bucket, closed the
    // same way and by the same field, which is why the pair lives in one table above rather than as two
    // special cases that could drift apart.
    private static string OutcomeFrom(string catalogued, PayloadDimensions? carrier) =>
        carrier?.Kind is SettlementKind.Refund && RefundOutcomes.TryGetValue(catalogued, out var refundOutcome)
            ? refundOutcome
            : catalogued;

    // Deliberately does NOT throw on a payload it cannot read, even though the extractor contract
    // permits it: the caller treats a throw as a declined row, which would drop the OUTCOME too — and the
    // outcome is still known from the type alone for every row a refund attempt is not, so a bad payload
    // has no business costing it. A row written before the provider was on these events has no such
    // property and lands here as well, so "Unknown" also means "the log predates #5065", which is honest:
    // it was a LiqPay guess before.
    private static PayloadDimensions? PayloadCarrier(string payload)
    {
        try
        {
            return JsonSerializer.Deserialize<PayloadDimensions>(payload);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string ProviderFrom(PayloadDimensions? carrier)
    {
        return carrier?.Provider switch
        {
            PaymentProvider.LiqPay => "LiqPay",
            PaymentProvider.Monobank => "Monobank",
            // #6406 — both in-person terminals share one bucket: the funnel asks which RAIL took the money.
            PaymentProvider.PrivatBankTerminal or PaymentProvider.MonobankTerminal => "POS",
            // Null is a settlement that never touched a real-money provider (Cash/Comp/WriteOff); an
            // unmapped number is a PaymentProvider added without a bucket here. Both are "Unknown"
            // rather than a guess, and neither may stop the row being counted.
            _ => Unknown,
        };
    }

    // Reads only the properties the two dimensions need out of the durable payload and ignores the rest, so
    // it does not have to track the shape of several different events — nor break when one of them gains a
    // field. Both are nullable because most of those events carry neither: an absent property is not a
    // wrong value, it is a different event or an older row.
    private sealed record PayloadDimensions(
        [property: JsonPropertyName("Provider")] PaymentProvider? Provider,
        [property: JsonPropertyName("Kind")] SettlementKind? Kind);

    private static string ShortTypeName(string fullTypeName)
    {
        var lastDot = fullTypeName.LastIndexOf('.');
        return lastDot < 0 ? fullTypeName : fullTypeName[(lastDot + 1)..];
    }
}
