// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Application.Platform;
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
// owners and administrators, each by their own actor scope — never the space's TENANT scope (#9427), which anyone whose session carries that
// tenant hears, a student of the studio among them. WHO sees a space item is still decided by the screen's own query on re-read.
//
// Best-effort, and it must be: it is one subscriber of an outbox message, and OutboxDrainer wraps all of a message's subscribers in one
// try/catch, so nothing here throws except cancellation. Idempotent by nature — delivery is at-least-once and a second signal only makes
// a screen re-read once more. The signal carries the item's id and no data.
internal sealed class ActionItemChangedOnActionItemChangedHandler(
    ILiveSignals signals,
    IPersonalDataSubjectResolver subjects,
    ISpaceAuthority authority,
    ILogger<ActionItemChangedOnActionItemChangedHandler> logger) : IOutboxEventHandler
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public string EventType => typeof(ActionItemChanged).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        try
        {
            var changed = JsonSerializer.Deserialize<ActionItemChanged>(message.Payload, Json);
            if (changed is null)
                return;

            var signal = new LiveSignal(LiveSignalKind.ActionItemChanged, changed.ActionItemId.Value);
            foreach (var scope in await ScopesOfAsync(changed, cancellationToken).ConfigureAwait(false))
                await signals.PublishAsync(scope, signal, cancellationToken).ConfigureAwait(false);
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

    private async Task<IReadOnlyList<LiveSignalScope>> ScopesOfAsync(ActionItemChanged changed, CancellationToken cancellationToken)
    {
        var prefix = $"{ActionItemRecipient.SpaceKind}:";
        if (changed.RecipientRef.StartsWith(prefix, StringComparison.Ordinal))
        {
            if (!Guid.TryParse(changed.RecipientRef.AsSpan(prefix.Length), out var space))
                return [];

            var admins = await authority.GetOwnersAndAdminsAsync(new TenantId(space), cancellationToken).ConfigureAwait(false);
            return [.. admins.Select(LiveSignalScope.ForActor)];
        }

        if (!RecipientRef.TryParse(changed.RecipientRef, out var recipient))
            return [];

        if (recipient.IsActor)
            return [LiveSignalScope.ForActor(new PlatformActorId(recipient.Id))];

        // A client ref is tenant-scoped: without the tenant the question has no answer, and guessing one would resolve the wrong person.
        if (changed.TenantId is not { } studio)
            return [];

        return await subjects.ResolveClientAsync(studio, recipient.Id, cancellationToken).ConfigureAwait(false) is { } person
            ? [LiveSignalScope.ForActor(person)]
            : [];
    }
}
