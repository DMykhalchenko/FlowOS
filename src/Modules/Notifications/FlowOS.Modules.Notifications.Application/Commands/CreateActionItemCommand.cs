// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Modules.Notifications.Application.Commands;

// Raised by a Web-composed outbox handler for the event that makes something a person has to do. Delivery is
// at-least-once, so this is idempotent: an item that already exists for the same (tenant, recipient, type, subject)
// is left as it is, whatever its status — a closed item never reopens, so a redelivered creating event arriving
// AFTER the resolution must not bring it back.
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
    private readonly IActionItemRepository _items;

    public CreateActionItemHandler(IActionItemRepository items) => _items = items;

    // True when a new item was stored, false when it already existed.
    public async Task<bool> HandleAsync(CreateActionItemCommand command, CancellationToken cancellationToken)
    {
        var existing = await _items
            .FindAsync(command.TenantId, command.Recipient.Value, command.Type, command.SubjectKind, command.SubjectId, cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null)
            return false;

        var item = ActionItem.Create(
            command.TenantId, command.Recipient, command.Type, command.SubjectKind, command.SubjectId,
            command.VisibleFromUtc, command.Now, command.DeadlineUtc, command.ClassStartsAtUtc);

        // A concurrent delivery may have committed the same key between the find and the add; the unique index
        // decides, and losing is the same outcome as finding it.
        return await _items.TryAddAsync(item, cancellationToken).ConfigureAwait(false);
    }
}
