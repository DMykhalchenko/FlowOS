// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Application.Privacy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.LiveSignals;

// #8467 — an action item opened, was resolved or expired, so the «Актуальне» block and the shell of the person it is addressed to
// re-read. Before this nothing published LiveSignalKind.ActionItemChanged: an item that opened by the clock, closed on another device
// or expired stayed on screen until a navigation, and a re-read straight after an action raced the outbox that closes the item.
//
// The recipient decides the scope, the same way ConversationMessageOnMessageSentHandler does: an `actor:` item goes to that person, a
// `client:` item to the account behind the studio's row for them (no account, no screen, nothing to tell), a `space:` item to the space's
// tenant — every administrator's screen, because WHO sees a space item is decided by the screen's own query on re-read.
//
// Best-effort, and it must be: it is one subscriber of an outbox message, and OutboxDrainer wraps all of a message's subscribers in one
// try/catch, so nothing here throws except cancellation. Idempotent by nature — delivery is at-least-once and a second signal only makes
// a screen re-read once more. The signal carries the item's id and no data.
internal sealed class ActionItemChangedOnActionItemChangedHandler(
    ILiveSignals signals,
    IPersonalDataSubjectResolver subjects,
    ILogger<ActionItemChangedOnActionItemChangedHandler> logger) : IOutboxEventHandler
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public string EventType => typeof(ActionItemChanged).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        try
        {
            var changed = JsonSerializer.Deserialize<ActionItemChanged>(message.Payload, Json);
            if (changed is null || await ScopeOfAsync(changed, cancellationToken).ConfigureAwait(false) is not { } scope)
                return;

            await signals.PublishAsync(
                scope,
                new LiveSignal(LiveSignalKind.ActionItemChanged, changed.ActionItemId.Value),
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Live signal for outbox message {MessageId} (an action item change) could not be published; the screen will catch up on its next read", message.Id);
        }
    }

    private async Task<LiveSignalScope?> ScopeOfAsync(ActionItemChanged changed, CancellationToken cancellationToken)
    {
        var prefix = $"{ActionItemRecipient.SpaceKind}:";
        if (changed.RecipientRef.StartsWith(prefix, StringComparison.Ordinal))
        {
            return Guid.TryParse(changed.RecipientRef.AsSpan(prefix.Length), out var space)
                ? LiveSignalScope.ForTenant(new TenantId(space))
                : null;
        }

        if (!RecipientRef.TryParse(changed.RecipientRef, out var recipient))
            return null;

        if (recipient.IsActor)
            return LiveSignalScope.ForActor(new PlatformActorId(recipient.Id));

        // A client ref is tenant-scoped: without the tenant the question has no answer, and guessing one would resolve the wrong person.
        if (changed.TenantId is not { } studio)
            return null;

        return await subjects.ResolveClientAsync(studio, recipient.Id, cancellationToken).ConfigureAwait(false) is { } person
            ? LiveSignalScope.ForActor(person)
            : null;
    }
}
