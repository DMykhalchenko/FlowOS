// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Modules.Notifications.Application.Commands;

// Raised by a Web-composed outbox handler for the event that makes something a person has to do. Delivery is
// at-least-once, so this is idempotent: an item that already exists for the same (tenant, recipient, type, subject)
// is left as it is, whatever its status — a closed item never reopens, so a redelivered creating event arriving
// AFTER the resolution must not bring it back. One exception of kind, not of that rule (#12322): the same charge can owe
// money back a second time (the difference of a move, then the rest on a cancellation), and for RefundOwed the item's
// VisibleFromUtc is when its obligation arose. A LATER obligation replaces the closed item with a new one.
public sealed record CreateActionItemCommand(
    TenantId? TenantId,
    ActionItemRecipient Recipient,
    ActionItemType Type,
    ActionItemSubjectKind SubjectKind,
    Guid SubjectId,
    DateTimeOffset VisibleFromUtc,
    DateTimeOffset? DeadlineUtc,
    DateTimeOffset? ClassStartsAtUtc,
    DateTimeOffset Now);

public sealed class CreateActionItemHandler
{
    // An event's time carries ticks PostgreSQL cuts off, so «the same obligation» is anything within a millisecond.
    private static readonly TimeSpan SameObligation = TimeSpan.FromMilliseconds(1);

    private readonly IActionItemRepository _items;

    public CreateActionItemHandler(IActionItemRepository items) => _items = items;

    // True when a new item was stored, false when it already existed.
    public async Task<bool> HandleAsync(CreateActionItemCommand command, CancellationToken cancellationToken)
    {
        var existing = await _items
            .FindAsync(command.TenantId, command.Recipient.Value, command.Type, command.SubjectKind, command.SubjectId, cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null)
        {
            if (!IsAboutAnEarlierObligation(existing, command))
                return false;

            // Saved before the add: the unique index holds one row per key. A failure in between is healed by redelivery.
            await _items.RemoveAsync(existing, cancellationToken).ConfigureAwait(false);
            await _items.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var item = ActionItem.Create(
            command.TenantId, command.Recipient, command.Type, command.SubjectKind, command.SubjectId,
            command.VisibleFromUtc, command.Now, command.DeadlineUtc, command.ClassStartsAtUtc);

        // A concurrent delivery may have committed the same key between the find and the add; the unique index
        // decides, and losing is the same outcome as finding it.
        return await _items.TryAddAsync(item, cancellationToken).ConfigureAwait(false);
    }

    private static bool IsAboutAnEarlierObligation(ActionItem existing, CreateActionItemCommand command) =>
        !existing.IsOpen
        && existing.Type switch
        {
            ActionItemType.RefundOwed => command.VisibleFromUtc - existing.VisibleFromUtc > SameObligation,

            // #13414 — the same administrator can be offered the space again after a refusal or a withdrawal. A second is enough to tell a new offer from a redelivery of the old one.
            ActionItemType.SpaceOwnershipOffer => command.VisibleFromUtc - existing.VisibleFromUtc > TimeSpan.FromSeconds(1),
            _ => false,
        };
}
