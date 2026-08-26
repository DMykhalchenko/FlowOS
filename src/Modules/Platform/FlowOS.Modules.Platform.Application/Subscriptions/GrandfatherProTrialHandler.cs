// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

// One-time Pro cutover backfill (#3185, owner ruling 2026-07-21: time-boxed auto-trial). Grants each
// supplied subject a Pro trial UNLESS it already has a subscription, so no studio already using Shop
// (#3181) or Gamification (#3182) is silently locked out when those become Pro-gated. The caller (the Web
// composition root) owns the cross-module enumeration of affected subjects and the trial length; this
// handler is the pure domain-orchestration seam the tests drive.
//
// Idempotent by design: a subject with ANY existing subscription — Trialing, Active, PastDue, Suspended or
// Cancelled — is skipped, so re-running on every boot grants nothing once the cutover has run, and a trial
// that has since lapsed is NEVER re-granted (that would hand a lapsed subject a fresh free runway on each
// deploy). The unique (subject_kind, subject_id) index is the hard backstop against a concurrent double-grant.
public sealed class GrandfatherProTrialHandler
{
    private readonly ISubscriptionRepository _subscriptions;

    public GrandfatherProTrialHandler(ISubscriptionRepository subscriptions) => _subscriptions = subscriptions;

    // Returns the number of subjects newly granted a trial (those already holding a subscription are
    // skipped and not counted). Stages every grant and commits once, so the whole backfill is one transaction.
    public async Task<int> GrantAsync(
        IReadOnlyCollection<SubscriptionSubject> subjects,
        DateTimeOffset now,
        TimeSpan trialLength,
        CancellationToken cancellationToken)
    {
        var granted = 0;
        foreach (var subject in subjects)
        {
            if (await _subscriptions.FindBySubjectAsync(subject, cancellationToken).ConfigureAwait(false) is not null)
                continue; // already has a subscription — never re-grant (a lapsed trial stays lapsed).

            // Grandfathered subjects never chose a period — default to Month, the legacy flat monthly
            // cadence this cutover always ran at (formerly PlatformBillingOptions.MonthlyPriceUah, since
            // removed — renewal now prices by BillingPeriod, #4531).
            var subscription = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, now, trialLength);
            await _subscriptions.AddAsync(subscription, cancellationToken).ConfigureAwait(false);
            granted++;
        }

        if (granted > 0)
            await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return granted;
    }
}
