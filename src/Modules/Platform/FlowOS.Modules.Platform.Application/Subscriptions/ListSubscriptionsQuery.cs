// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

/// <summary>
/// The platform operator's ledger of every subscription and the discount on it (#4571).
/// </summary>
/// <remarks>
/// The read half of the comp surface: <see cref="Billing.GrantSubscriptionDiscountHandler"/> writes a
/// discount, this says which subjects already carry one. Deliberately NOT filtered to discounted rows —
/// an operator grants a comp to a subject that does not have one yet, so the ledger has to show both.
/// The subject stays an opaque (Kind, Id) here: resolving it to a studio name or a practitioner's address
/// needs Identity, which only the Web layer may read (#3142).
/// </remarks>
public sealed record ListSubscriptionsQuery;

/// <summary>
/// The ledger, and whether it is the WHOLE ledger.
/// </summary>
/// <remarks>
/// A bound that truncates silently is worse here than a bound that refuses: the rows dropped are the
/// oldest-STARTED ones, which is exactly where a long-standing partner comp lives — and the surface's own
/// argument is that a comp nobody can see is a cost nobody can stop. So the handler reads one row past
/// its limit purely to answer this, and the page says so instead of reporting the truncated count as the
/// total.
/// </remarks>
public sealed record SubscriptionLedger(IReadOnlyList<SubscriptionLedgerItem> Items, bool Truncated);

// #4917 — the operator's read of #4890's evidence: which editions this subject accepted, when, and under
// which order. AcceptedTerms is empty (never null) on a row with no acceptance — a historical subscription
// or a grandfather-backfilled trial — which the page renders as an absent disclosure, not an empty one.
//
// #5202 — the invoice fields carry the one Issued-and-unconfirmed invoice, if any. `Subscription.IssueInvoice`
// refuses a second open invoice, so there is never more than one to surface; null means no invoice is
// currently awaiting confirmation.
public sealed record SubscriptionLedgerItem(
    SubscriptionSubjectKind SubjectKind,
    Guid SubjectId,
    SubscriptionStatus Status,
    DateTimeOffset? TrialEndsAt,
    DateTimeOffset? CurrentPeriodEndsAt,
    DateTimeOffset? CancelledAt,
    int? DiscountPercentOff,
    string? DiscountReason,
    int? DiscountRemainingPeriods,
    IReadOnlyList<AcceptedLegalDocument> AcceptedTerms,
    DateTimeOffset? TermsAcceptedAt,
    string? TermsAcceptanceOrderId,
    SubscriptionInvoiceId? PendingInvoiceId,
    string? PendingInvoiceReference,
    long? PendingInvoiceAmountKopecks,
    // #12379 — when the charge now in flight was started, so the ledger can mark one the acquirer never answered.
    DateTimeOffset? ChargeInitiatedAt = null);

public sealed class ListSubscriptionsQueryHandler
{
    // FlowOS sells one paid tier (DEC-093) to a subject count that is small by construction; when it is
    // not, this bound is where pagination gets added. Same bound as the two sibling operator queues.
    private const int Limit = 200;

    private readonly ISubscriptionRepository _subscriptions;

    public ListSubscriptionsQueryHandler(ISubscriptionRepository subscriptions) => _subscriptions = subscriptions;

    public async Task<SubscriptionLedger> HandleAsync(
        ListSubscriptionsQuery query, CancellationToken cancellationToken)
    {
        // One past the limit, so "there are more" is a fact this read established rather than a guess.
        var subscriptions = await _subscriptions.ListAllAsync(Limit + 1, cancellationToken).ConfigureAwait(false);
        var truncated = subscriptions.Count > Limit;

        return new SubscriptionLedger([.. subscriptions.Take(Limit).Select(s =>
        {
            // At most one Issued invoice can ever exist at a time — IssueInvoice refuses a second open one.
            var pending = s.Invoices.FirstOrDefault(i => i.Status == SubscriptionInvoiceStatus.Issued);
            return new SubscriptionLedgerItem(
                s.Subject.Kind,
                s.Subject.Id,
                s.Status,
                s.TrialEndsAt,
                s.CurrentPeriodEndsAt,
                s.CancelledAt,
                s.Discount?.PercentOff,
                s.Discount?.Reason,
                s.Discount?.RemainingPeriods,
                s.AcceptedTerms,
                s.TermsAcceptedAt,
                s.TermsAcceptanceOrderId,
                pending?.Id,
                pending?.Reference,
                pending?.AmountKopecks,
                s.ChargeInitiatedAt);
        })], truncated);
    }
}
