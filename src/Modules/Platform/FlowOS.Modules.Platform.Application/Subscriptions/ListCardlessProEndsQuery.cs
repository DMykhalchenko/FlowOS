// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

/// <summary>#12093 / DEC-429 — every Pro that will end within <see cref="Within"/> because its card can no longer be charged.</summary>
public sealed record ListCardlessProEndsQuery(TimeSpan Within);

public sealed record CardlessProEnd(SubscriptionId SubscriptionId, SubscriptionSubject Subject, DateTimeOffset EndsAt);

public sealed class ListCardlessProEndsHandler
{
    private readonly ISubscriptionRepository _subscriptions;
    private readonly IBillingPaymentMethodRepository _paymentMethods;
    private readonly TimeProvider _clock;

    public ListCardlessProEndsHandler(ISubscriptionRepository subscriptions, IBillingPaymentMethodRepository paymentMethods, TimeProvider clock)
    {
        _subscriptions = subscriptions;
        _paymentMethods = paymentMethods;
        _clock = clock;
    }

    public async Task<IReadOnlyList<CardlessProEnd>> HandleAsync(ListCardlessProEndsQuery query, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var ending = await _subscriptions.FindCardedEndingBetweenAsync(now, now + query.Within, cancellationToken).ConfigureAwait(false);

        var found = new List<CardlessProEnd>();
        foreach (var subscription in ending)
        {
            var method = await _paymentMethods.FindByIdAsync(subscription.PaymentMethodId!.Value, cancellationToken).ConfigureAwait(false);
            if (subscription.EndsForLackOfCardAt(method?.Status == BillingPaymentMethodStatus.Active, now) is { } endsAt)
                found.Add(new CardlessProEnd(subscription.Id, subscription.Subject, endsAt));
        }

        return found;
    }
}
