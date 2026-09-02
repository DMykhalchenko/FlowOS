// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

// #4901 — the live, act-triggered sibling of ProCutoverGrandfatherBackfill: that one enumerates PAST usage
// once at boot, this grants the SAME trial the moment a subject first meets a Pro gate. Both go through
// GrandfatherProTrialHandler, so every invariant (idempotent by subject, never re-grants a lapsed trial,
// the unique (subject_kind, subject_id) index as the race backstop) and the SubscriptionTrialStarted event
// fire identically for either path.
public sealed class ProTrialGrantService : IProTrialGrantService
{
    // The first-act trial runway — the same length the pre-cutover grandfather grant uses
    // (ProCutoverGrandfatherBackfill.TrialLength), so a subject who could hit either mechanism sees one
    // consistent trial length regardless of which one grants it.
    private static readonly TimeSpan TrialLength = TimeSpan.FromDays(14);

    private readonly GrandfatherProTrialHandler _handler;
    private readonly TimeProvider _clock;

    public ProTrialGrantService(GrandfatherProTrialHandler handler, TimeProvider? clock = null)
    {
        _handler = handler;
        _clock = clock ?? TimeProvider.System;
    }

    public Task<bool> EnsureTrialAsync(TenantId tenant, CancellationToken cancellationToken)
        => EnsureTrialAsync(SubscriptionSubject.Studio(tenant), cancellationToken);

    public Task<bool> EnsureTrialAsync(PlatformActorId actor, CancellationToken cancellationToken)
        => EnsureTrialAsync(SubscriptionSubject.Practitioner(actor), cancellationToken);

    private async Task<bool> EnsureTrialAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
    {
        var granted = await _handler
            .GrantAsync([subject], _clock.GetUtcNow(), TrialLength, cancellationToken)
            .ConfigureAwait(false);
        return granted > 0;
    }
}
