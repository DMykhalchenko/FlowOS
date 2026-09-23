// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

// #6036 — the self-service counterpart to RequestSubscriptionCancellationCommand: the subject (not an
// operator) names who signs on its behalf, once, before any PeriodAct/LicenceContract request can open.
public sealed record SetSignerIdentityCommand(SubscriptionSubject Subject, SigningIdentity Identity);

public sealed class SetSignerIdentityHandler
{
    private readonly ISubscriptionRepository _subscriptions;

    public SetSignerIdentityHandler(ISubscriptionRepository subscriptions)
    {
        _subscriptions = subscriptions;
    }

    public async Task HandleAsync(SetSignerIdentityCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var subscription = await _subscriptions.FindBySubjectAsync(command.Subject, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("platform.subscription.not_found");

        subscription.SetSignerIdentity(command.Identity, now);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
