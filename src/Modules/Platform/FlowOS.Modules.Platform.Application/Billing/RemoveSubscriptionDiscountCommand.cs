// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// #4575 — an operator ends a discount before it ran out on its own, the counterpart to Grant. Without
// this, a comp granted through /platform/subscriptions could be REPLACED but never LIFTED, and the
// workaround-shaped answer — granting 1% — records a discount nobody agreed to and keeps the subject
// discounted forever. Admin-only, the same as GrantSubscriptionDiscountCommand: the authorization
// boundary lives at the caller (Web surface), not here.
public sealed record RemoveSubscriptionDiscountCommand(SubscriptionSubject Subject);

public sealed class RemoveSubscriptionDiscountHandler
{
    private readonly ISubscriptionRepository _subscriptions;

    public RemoveSubscriptionDiscountHandler(ISubscriptionRepository subscriptions)
    {
        _subscriptions = subscriptions;
    }

    public async Task HandleAsync(RemoveSubscriptionDiscountCommand command, CancellationToken cancellationToken)
    {
        var subscription = await _subscriptions.FindBySubjectAsync(command.Subject, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("platform.subscription.not_found");

        // Refuses with platform.subscription.no_discount_to_remove when there is nothing to lift — the
        // aggregate is the authority, so no pre-check here would add anything but a second opinion.
        subscription.RemoveDiscount(DateTimeOffset.UtcNow);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
