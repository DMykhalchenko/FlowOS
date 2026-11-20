// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Modules.Notifications.Application.Queries;

// A row of «Потребує дії» (open) or an informational row of the inbox (closed). `ForSpace` is true for an item
// addressed to a space (D24-Q9a): the screen can say «для студії» without parsing the recipient.
public sealed record ActionItemDto(
    Guid Id,
    ActionItemType Type,
    ActionItemSubjectKind SubjectKind,
    Guid SubjectId,
    DateTimeOffset? DeadlineUtc,
    DateTimeOffset VisibleFromUtc,
    DateTimeOffset? ClassStartsAtUtc,
    ActionItemStatus Status,
    DateTimeOffset? ClosedAtUtc,
    bool ForSpace,
    // #8142 — the space the item belongs to; null for a person's own item. The class row reads the sum of a booking's debt or a payment's refund in THAT space.
    Guid? TenantId,
    ActionItemClosedBy ClosedBy = ActionItemClosedBy.Event)
{
    public static ActionItemDto From(ActionItem item) => new(
        item.Id.Value, item.Type, item.SubjectKind, item.SubjectId, item.DeadlineUtc, item.VisibleFromUtc,
        item.ClassStartsAtUtc, item.Status, item.ClosedAtUtc,
        item.RecipientRef.StartsWith(ActionItemRecipient.SpaceKind + ":", StringComparison.Ordinal),
        item.TenantId?.Value, item.ClosedBy);
}
