// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed class MoveNotificationRecordsOnMergeHandler
{
    private const string ActorRecipientPrefix = "actor:";

    private readonly IActionItemRepository _actionItems;
    private readonly IPushSubscriptionRepository _pushSubscriptions;

    public MoveNotificationRecordsOnMergeHandler(
        IActionItemRepository actionItems,
        IPushSubscriptionRepository pushSubscriptions)
    {
        _actionItems = actionItems;
        _pushSubscriptions = pushSubscriptions;
    }

    // Reads the retired side fresh on every call, so a redelivery of PlatformAccountsMerged (at-least-once,
    // ADR-0015) finds nothing left and no-ops. An item the survivor already holds under the same
    // (tenant, type, subject) key cannot move without breaking ux_action_items_recipient_type_subject, and the
    // survivor's own item is the same fact — so the survivor's wins and the retired duplicate is removed.
    public async Task HandleAsync(MoveNotificationRecordsOnMergeCommand command, CancellationToken cancellationToken)
    {
        var survivorRef = ActorRecipientPrefix + command.SurvivorAccountId;
        var retiredItems = await _actionItems
            .GetByRecipientAcrossTenantsAsync(ActorRecipientPrefix + command.RetiredAccountId, cancellationToken)
            .ConfigureAwait(false);

        var anyChange = false;
        foreach (var item in retiredItems)
        {
            var survivorsItem = await _actionItems
                .FindAsync(item.TenantId, survivorRef, item.Type, item.SubjectKind, item.SubjectId, cancellationToken)
                .ConfigureAwait(false);

            if (survivorsItem is null)
                item.ReassignRecipient(survivorRef);
            else
                await _actionItems.RemoveAsync(item, cancellationToken).ConfigureAwait(false);

            anyChange = true;
        }

        var subscriptions = await _pushSubscriptions
            .GetByActorAsync(PlatformActorId.From(command.RetiredAccountId), cancellationToken)
            .ConfigureAwait(false);
        foreach (var subscription in subscriptions)
        {
            await _pushSubscriptions.RemoveAsync(subscription, cancellationToken).ConfigureAwait(false);
            anyChange = true;
        }

        // Both repositories share one DbContext per outbox-handler scope, so one save flushes every change above.
        if (anyChange)
            await _actionItems.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
