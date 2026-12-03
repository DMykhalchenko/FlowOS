// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// #12068 — the Pro card a person saved for their OWN subscription goes with an executed account deletion (DEC-303 item 2): every
/// card-on-file of the practitioner subject is revoked (the renewal sweep charges only an Active one) and its token erased (the one thing that
/// can charge). The audit row stays: who, when, which brand.
/// </summary>
/// <remarks>
/// A space's card is the space's (its subject is the studio, DEC-115), not the person's, and is not touched here.
/// Idempotent: Revoke and EraseToken are no-ops on a row already done, so a redelivery changes nothing.
/// </remarks>
public sealed record ErasePersonBillingMethodsCommand(PlatformActorId ActorId);

public sealed class ErasePersonBillingMethodsHandler(IBillingPaymentMethodRepository methods, ISubscriptionRepository subscriptions, TimeProvider clock)
{
    public async Task<int> HandleAsync(ErasePersonBillingMethodsCommand command, CancellationToken cancellationToken)
    {
        var owned = await methods.GetBySubjectAsync(SubscriptionSubject.Practitioner(command.ActorId), cancellationToken).ConfigureAwait(false);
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

        // The card's port shares the subscriptions' PlatformDbContext and leaves the commit to it.
        if (erased > 0)
            await subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return erased;
    }
}
