// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

/// <summary>#12093 / DEC-429 — when this subject's Pro will end because the card on record can no longer be charged; null when it will not.</summary>
public sealed record GetCardlessProEndQuery(SubscriptionSubject Subject);

public sealed class GetCardlessProEndHandler
{
    private readonly ISubscriptionRepository _subscriptions;
    private readonly IBillingPaymentMethodRepository _paymentMethods;
    private readonly TimeProvider _clock;

    public GetCardlessProEndHandler(ISubscriptionRepository subscriptions, IBillingPaymentMethodRepository paymentMethods, TimeProvider clock)
    {
        _subscriptions = subscriptions;
        _paymentMethods = paymentMethods;
        _clock = clock;
    }

    public async Task<DateTimeOffset?> HandleAsync(GetCardlessProEndQuery query, CancellationToken cancellationToken)
    {
        var subscription = await _subscriptions.FindBySubjectAsync(query.Subject, cancellationToken).ConfigureAwait(false);
        if (subscription?.PaymentMethodId is not { } methodId)
            return null;

        var method = await _paymentMethods.FindByIdAsync(methodId, cancellationToken).ConfigureAwait(false);
        return subscription.EndsForLackOfCardAt(method?.Status == BillingPaymentMethodStatus.Active, _clock.GetUtcNow());
    }
}
