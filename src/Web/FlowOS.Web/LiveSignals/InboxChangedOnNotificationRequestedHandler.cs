// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Application.Privacy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.LiveSignals;

// The first consumer of ILiveSignals (#7452): a notification was requested for a person → their «Вхідні» changed
// → the screens they have open re-read it. It exists today because the event already does: NotificationRequested
// carries the recipient. The other three kinds wait for their events (ActionItemChanged for A4, ConversationMessage
// for A2) — adding a kind is a handler like this one, not a change to the broker.
//
// Lives in Web because Web is the composition root: Notifications must not reference the broker's implementation, and
// no module publishes a signal (a guard says so).
//
// BEST-EFFORT, and it must be: OutboxDrainer wraps all of one message's subscribers in a single try/catch, so an
// exception thrown here would mark NotificationRequested failed for EVERY other subscriber of it — and the
// notification itself is delivered by one of them. A missing live update costs a screen five seconds more; a poisoned
// message costs the notification. So nothing in HandleAsync throws except cancellation.
//
// Idempotent by nature: delivery is at-least-once, and a second InboxChanged for the same notification only makes a
// screen re-read once more. The event is raised once per CHANNEL, so a notification sent by two channels signals twice;
// the screen cannot tell and does not need to.
internal sealed class InboxChangedOnNotificationRequestedHandler(
    ILiveSignals signals,
    IPersonalDataSubjectResolver subjects,
    ILogger<InboxChangedOnNotificationRequestedHandler> logger) : IOutboxEventHandler
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public string EventType => typeof(NotificationRequested).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        try
        {
            var recipient = ReadRecipient(message.Payload);
            if (recipient is not { } who)
                return;

            var actor = await ResolveActorAsync(who, message.TenantId, cancellationToken).ConfigureAwait(false);
            if (actor is not { } person)
                return;

            await signals.PublishAsync(
                LiveSignalScope.ForActor(person),
                new LiveSignal(LiveSignalKind.InboxChanged, message.Id),
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Live signal for notification message {MessageId} could not be published; the screen will catch up on its next read", message.Id);
        }
    }

    // An ACTOR ref is the person; a CLIENT ref is a studio's row for a person and is resolved to the account behind
    // it — a client with no account has no screen open, so there is nobody to tell and the signal is dropped.
    private async Task<PlatformActorId?> ResolveActorAsync(RecipientRef recipient, TenantId? tenant, CancellationToken cancellationToken)
    {
        if (recipient.IsActor)
            return new PlatformActorId(recipient.Id);

        // A client ref is tenant-scoped: without the tenant the question has no answer, and guessing one would
        // resolve the wrong person.
        return tenant is { } studio
            ? await subjects.ResolveClientAsync(studio, recipient.Id, cancellationToken).ConfigureAwait(false)
            : null;
    }

    private RecipientRef? ReadRecipient(string payload)
    {
        var parsed = JsonSerializer.Deserialize<Payload>(payload, Json);
        return RecipientRef.TryParse(parsed?.RecipientRef, out var recipient) ? recipient : null;
    }

    private sealed record Payload(string? RecipientRef);
}
