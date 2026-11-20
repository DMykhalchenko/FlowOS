// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed record MoveNotificationRecordsOnClientsMergedCommand(TenantId TenantId, Guid SurvivorClientId, Guid RetiredClientId);

public sealed record MoveNotificationRecordsOnClientsMergedResult(int SubjectsRepointed, int RequestsMoved, int RequestsSkipped, int ItemsMoved, int ItemsDropped);

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two clients. Three things in this module name a client:
//   · host-addressed notifications ABOUT the retired client (the SubjectClientId parameter) now name the survivor, so the erasure of the survivor still finds them;
//   · requests still to be SENT to the retired client (`client:<id>`) go to the survivor — the tombstone has no address, so the delivery would fail. A request the
//     survivor already holds under the same (correlation, channel, template) is left, because a retry resets a row to `Requested` and the filtered unique index would
//     refuse a second one — and the survivor's own is the same fact;
//   · action items addressed to the retired client move to the survivor, and a duplicate the survivor already holds is dropped (its wins) — the account-merge step's rule.
// Delivered requests are history and stay as they were; an in-app row has no dispatcher and stays too. Re-runnable: it reads the retired client's rows fresh, so a
// redelivery finds nothing left (a skipped request is read again and skipped again).
public sealed class MoveNotificationRecordsOnClientsMergedHandler
{
    private const int BatchSize = 500;

    private readonly INotificationErasureStore _subjects;
    private readonly INotificationClientMergeStore _requests;
    private readonly IActionItemRepository _items;

    public MoveNotificationRecordsOnClientsMergedHandler(INotificationErasureStore subjects, INotificationClientMergeStore requests, IActionItemRepository items)
    {
        _subjects = subjects;
        _requests = requests;
        _items = items;
    }

    public async Task<MoveNotificationRecordsOnClientsMergedResult> HandleAsync(MoveNotificationRecordsOnClientsMergedCommand command, CancellationToken cancellationToken)
    {
        var repointed = 0;
        while (true)
        {
            var batch = await _subjects.GetBySubjectClientAsync(command.TenantId, command.RetiredClientId, BatchSize, cancellationToken).ConfigureAwait(false);
            if (batch.Count == 0)
                break;

            var changed = batch.Count(n => n.RepointSubjectClient(command.RetiredClientId, command.SurvivorClientId));
            await _subjects.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            repointed += changed;
            if (changed == 0)
                break;
        }

        var from = RecipientRef.ForClient(command.RetiredClientId).ToString();
        var to = RecipientRef.ForClient(command.SurvivorClientId).ToString();

        // Batches until one moves nothing: a request left on the retired client (a collision) is read again, so it is counted once, by id, and the loop ends on it.
        var moved = 0;
        var skippedIds = new HashSet<Guid>();
        while (true)
        {
            var undelivered = await _requests.GetUndeliveredByRecipientAsync(command.TenantId, from, BatchSize, cancellationToken).ConfigureAwait(false);
            var movedHere = 0;
            foreach (var request in undelivered)
            {
                if (await _requests.HoldsUndeliveredAsync(command.TenantId, to, request.CorrelationKey, request.Channel, request.TemplateKey, cancellationToken).ConfigureAwait(false))
                {
                    skippedIds.Add(request.Id.Value);
                    continue;
                }

                if (request.MoveUndeliveredRecipient(from, to))
                    movedHere++;
            }

            if (movedHere == 0)
                break;

            await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            moved += movedHere;
        }

        var itemsMoved = 0;
        var itemsDropped = 0;
        var retiredItems = (await _items.GetByRecipientAcrossTenantsAsync(from, cancellationToken).ConfigureAwait(false))
            .Where(i => i.TenantId == command.TenantId).ToList();
        foreach (var item in retiredItems)
        {
            var theirs = await _items.FindAsync(item.TenantId, to, item.Type, item.SubjectKind, item.SubjectId, cancellationToken).ConfigureAwait(false);
            if (theirs is null)
            {
                item.ReassignRecipient(to);
                itemsMoved++;
            }
            else
            {
                await _items.RemoveAsync(item, cancellationToken).ConfigureAwait(false);
                itemsDropped++;
            }
        }

        if (retiredItems.Count > 0)
            await _items.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new MoveNotificationRecordsOnClientsMergedResult(repointed, moved, skippedIds.Count, itemsMoved, itemsDropped);
    }
}
