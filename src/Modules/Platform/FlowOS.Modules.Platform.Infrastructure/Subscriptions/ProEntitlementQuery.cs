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
    public ProEntitlementQuery(ISubscriptionRepository subscriptions) => _subscriptions = subscriptions;

    public Task<bool> IsProAsync(TenantId tenant, CancellationToken cancellationToken)
        => IsProAsync(SubscriptionSubject.Studio(tenant), cancellationToken);

    public Task<bool> IsProAsync(PlatformActorId actor, CancellationToken cancellationToken)
        => IsProAsync(SubscriptionSubject.Practitioner(actor), cancellationToken);

    private async Task<bool> IsProAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
    {
        var subscription = await _subscriptions.FindBySubjectAsync(subject, cancellationToken).ConfigureAwait(false);
        return subscription is not null && subscription.GrantsPro(DateTimeOffset.UtcNow);
    }
}
