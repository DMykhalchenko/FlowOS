// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

// Persistence for the Pro Subscription aggregate (#3178). Keyed by the discriminated subject — the
// entitlement gate (#3179) and the billing lifecycle (#3180) both resolve a subject's subscription
// through this one port. A null result means the subject has NO subscription, i.e. the free/core product.
public interface ISubscriptionRepository
{
    Task<Subscription?> FindBySubjectAsync(SubscriptionSubject subject, CancellationToken cancellationToken);

    // The renewal scheduler's due set (#3212): a Trialing subject at trial end with a card (trial-convert),
    // OR an Active/PastDue subject whose NextChargeAt has arrived with a card (renewal). Excludes any row
    // with a charge already in flight (ChargeInitiatedAt != null) so a re-sweep never double-charges. A
    // no-card trial past its end is NOT returned here — that lapses via ExpireTrial, no provider call.
    Task<IReadOnlyList<Subscription>> FindDueForChargeAsync(DateTimeOffset now, CancellationToken cancellationToken);

    // In-flight charges whose result never arrived (#3212): ChargeInitiatedAt older than the reconciliation
    // timeout. The scheduler settles each by a status re-query, never a re-charge.
    Task<IReadOnlyList<Subscription>> FindStuckInFlightAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);

    // No-card trials that reached their end and must lapse (#3180f) → ExpireTrial, no provider call. HARD
    // (Tesseract #3214): this MUST exclude carded (PaymentMethodId != null) AND armed (ChargeInitiatedAt !=
    // null) trials — otherwise a paid convert-charge in flight could be lapsed to Suspended between
    // BeginCharge and its callback, and the success callback (which requires Trialing) would then find
    // Suspended and silently no-op, losing a paid subject. A no-card trial can never be armed (BeginCharge
    // needs a card), so PaymentMethodId == null already implies not-armed; the ChargeInitiatedAt == null
    // clause is the belt-and-braces that states the invariant.
    Task<IReadOnlyList<Subscription>> FindTrialsToExpireAsync(DateTimeOffset now, CancellationToken cancellationToken);

    // Subjects who asked to leave (#4482) whose current period/trial has now actually ended: a Trialing row
    // past TrialEndsAt, or an Active row past CurrentPeriodEndsAt. No separate "effective at" column is
    // needed — CancelRequested plus the existing period-end fields already say when. Excludes PastDue by
    // construction: ScheduleCancellation refuses that status, so a PastDue+CancelRequested row cannot exist.
    Task<IReadOnlyList<Subscription>> FindDueForCancellationAsync(DateTimeOffset now, CancellationToken cancellationToken);

    // #12093 — subscriptions with a card on record whose paid period (Active) or trial (Trialing) ends after `from` and no later than `to`;
    // the caller judges whether that card can still be charged. Default member for the same reason as ListForStudiosAsync.
    Task<IReadOnlyList<Subscription>> FindCardedEndingBetweenAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => throw new NotSupportedException("FindCardedEndingBetweenAsync must be implemented by the real repository.");

    // The operator ledger's whole read (#4571): every subscription, newest first, bounded. Unfiltered by
    // design — the comp surface must show subjects WITHOUT a discount too, since those are the ones an
    // operator comes to grant one to.
    Task<IReadOnlyList<Subscription>> ListAllAsync(int limit, CancellationToken cancellationToken);

    /// <summary>Every subscription's status right now — for #5990's metrics page, same current-state shape
    /// as <c>IPlatformAdminStudioRepository.CountByStatusAsync</c>.</summary>
    Task<IReadOnlyDictionary<SubscriptionStatus, int>> CountByStatusAsync(CancellationToken cancellationToken);

    // #7555 (D34-S1) — the subscription of every studio, for the operator's directory: which studios grant Pro right now. One row per studio at most
    // (uq_subscriptions_subject). Default member so the many test fakes stay unchanged; the real repository answers.
    Task<IReadOnlyList<Subscription>> ListForStudiosAsync(CancellationToken cancellationToken)
        => throw new NotSupportedException("ListForStudiosAsync must be implemented by the real repository.");

    Task<IReadOnlyList<Subscription>> FindWithCheckoutVisitorOfAsync(PlatformActorId buyer, CancellationToken cancellationToken);

    Task AddAsync(Subscription subscription, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    // A raw, CONDITIONAL write for the acquirer reference recorded after a token-charge POST returns
    // (#5192) — deliberately NOT a load-mutate-SaveChangesAsync round trip on the aggregate the caller
    // already holds. That instance was loaded BEFORE the POST and is never reloaded, so it cannot see a
    // webhook that reconciled (and cleared) this SAME charge on a different DbContext scope in the
    // meantime; a plain save would then write a now-stale reference back over a row the marker no longer
    // exists on. Scoping the write to "only if PendingChargeOrderId still equals orderId" as ONE atomic
    // statement closes that race — losing it is a silent, correct no-op, not a corruption.
    Task RecordAcquirerReferenceIfStillInFlightAsync(
        SubscriptionSubject subject, string orderId, string acquirerReference, CancellationToken cancellationToken);
}
