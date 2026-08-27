// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

// #3179 — resolves the Pro gate by reading the Subscription aggregate (#3178) directly: find the subject's
// subscription and ask GrantsPro. No subscription → not Pro (the free product). Synchronous, no event.
public sealed class ProEntitlementQuery : IProEntitlementQuery
{
    private readonly ISubscriptionRepository _subscriptions;
    private readonly TimeProvider _clock;

    // #4591 — the clock is a PARAMETER because "does this subscription grant Pro right now" is a question
    // about a moment, and a caller that has pinned a moment must be able to say which one. Reading the
    // ambient clock here made that impossible from the outside, and the cost was not hypothetical: a unit
    // test pinned Now = 2026-08-26T12:00Z against a one-day bridge trial, the two clocks agreed for exactly
    // 24 hours, and then main went red at 12:00Z on the 27th with no commit involved — taking out two
    // unrelated PRs whose diffs contained no C# at all. Optional-defaulting-to-System, the same shape the
    // Attendance handlers use, so production composition is unchanged and no DI registration is required.
    public ProEntitlementQuery(ISubscriptionRepository subscriptions, TimeProvider? clock = null)
    {
        _subscriptions = subscriptions;
        _clock = clock ?? TimeProvider.System;
    }

    public Task<bool> IsProAsync(TenantId tenant, CancellationToken cancellationToken)
        => IsProAsync(SubscriptionSubject.Studio(tenant), cancellationToken);

    public Task<bool> IsProAsync(PlatformActorId actor, CancellationToken cancellationToken)
        => IsProAsync(SubscriptionSubject.Practitioner(actor), cancellationToken);

    private async Task<bool> IsProAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
    {
        var subscription = await _subscriptions.FindBySubjectAsync(subject, cancellationToken).ConfigureAwait(false);
        return subscription is not null && subscription.GrantsPro(_clock.GetUtcNow());
    }

    public Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken cancellationToken)
        => IsAtLeastAsync(SubscriptionSubject.Studio(tenant), minimumTier, cancellationToken);

    public Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken cancellationToken)
        => IsAtLeastAsync(SubscriptionSubject.Practitioner(actor), minimumTier, cancellationToken);

    private async Task<bool> IsAtLeastAsync(SubscriptionSubject subject, ProTier minimumTier, CancellationToken cancellationToken)
    {
        var subscription = await _subscriptions.FindBySubjectAsync(subject, cancellationToken).ConfigureAwait(false);
        return subscription is not null && subscription.GrantsAtLeast(ToPlan(minimumTier), _clock.GetUtcNow());
    }

    // ProTier is the BuildingBlocks-facing rank (#4476); this is the one place it maps onto Platform's own
    // SubscriptionPlan so the price-rank table (SubscriptionTierRank) stays the single source of truth.
    private static SubscriptionPlan ToPlan(ProTier tier) => tier switch
    {
        ProTier.Starter => SubscriptionPlan.Starter,
        ProTier.Growth => SubscriptionPlan.Pro,
        ProTier.Business => SubscriptionPlan.Business,
        _ => throw new InvalidOperationException("platform.subscription.unknown_pro_tier"),
    };
}
