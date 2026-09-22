// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

/// <summary>Every subscription's status right now — #5990's metrics page. No subject is named, so no audit.</summary>
public sealed record GetSubscriptionStatusCountsQuery;

public sealed class GetSubscriptionStatusCountsQueryHandler
{
    private readonly ISubscriptionRepository _subscriptions;

    public GetSubscriptionStatusCountsQueryHandler(ISubscriptionRepository subscriptions) => _subscriptions = subscriptions;

    public Task<IReadOnlyDictionary<SubscriptionStatus, int>> HandleAsync(
        GetSubscriptionStatusCountsQuery query, CancellationToken cancellationToken)
        => _subscriptions.CountByStatusAsync(cancellationToken);
}
