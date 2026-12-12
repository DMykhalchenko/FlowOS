// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// #12068 / DEC-429 — an executed account deletion (DEC-303 item 2) ends every card-on-file the person saved, a space's included, and every card of
/// their own subscription: revoked (the renewal sweep charges only an Active one) and its token erased (the one thing that can charge). The audit
/// row stays: who, when, which brand.
/// </summary>
/// <remarks>
/// The period already paid stays; the subscription then follows the «no payment method» path.
/// Idempotent: Revoke and EraseToken are no-ops on a row already done, so a redelivery changes nothing.
/// </remarks>
public sealed record ErasePersonBillingMethodsCommand(PlatformActorId ActorId);

public sealed class ErasePersonBillingMethodsHandler(IBillingPaymentMethodRepository methods, ISubscriptionRepository subscriptions, TimeProvider clock)
{
    public async Task<int> HandleAsync(ErasePersonBillingMethodsCommand command, CancellationToken cancellationToken)
    {
        var owned = await methods.GetOfPersonAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        var erased = 0;
        foreach (var method in owned)
        {
            if (method.Status == BillingPaymentMethodStatus.Revoked && string.IsNullOrEmpty(method.Token.Value))
                continue;

            method.Revoke(now);
            method.EraseToken(now);
            erased++;
        }

        // #12756 — and the analytics visitor of a checkout they opened and never paid.
        var checkouts = await subscriptions.FindWithCheckoutVisitorOfAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        foreach (var subscription in checkouts)
            subscription.ForgetCheckoutVisitor();

        // The card's port shares the subscriptions' PlatformDbContext and leaves the commit to it.
        if (erased > 0 || checkouts.Count > 0)
            await subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return erased;
    }
}
