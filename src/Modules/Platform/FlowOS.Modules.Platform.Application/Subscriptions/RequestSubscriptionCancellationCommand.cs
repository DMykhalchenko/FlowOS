// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

// #4482 — the self-service cancel action named in #3184b but never wired: a StudioOwner/practitioner asks
// to leave. This only calls Subscription.ScheduleCancellation — access continues until the current
// period/trial ends, then SubscriptionBillingScheduler's finalize sweep applies the actual Cancel().
public sealed record RequestSubscriptionCancellationCommand(SubscriptionSubject Subject);

public sealed class RequestSubscriptionCancellationHandler
{
    private readonly ISubscriptionRepository _subscriptions;

    public RequestSubscriptionCancellationHandler(ISubscriptionRepository subscriptions)
    {
        _subscriptions = subscriptions;
    }

    public Task HandleAsync(RequestSubscriptionCancellationCommand command, DateTimeOffset now, CancellationToken cancellationToken)
        => SubscriptionConflict.RunAsync(() => HandleOnceAsync(command, now, cancellationToken));

    private async Task HandleOnceAsync(RequestSubscriptionCancellationCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var subscription = await _subscriptions.FindBySubjectAsync(command.Subject, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("platform.subscription.not_found");

        subscription.ScheduleCancellation(now);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
